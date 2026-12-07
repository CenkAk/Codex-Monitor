using System.Diagnostics;
using System.Net;
using System.Security.Cryptography;

namespace Kesila.Updates;

public sealed class UpdateClient : IDisposable
{
    private const int BufferSize = 64 * 1024;
    private static readonly TimeSpan CheckTimeout = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan DownloadTimeout = TimeSpan.FromMinutes(30);
    private static readonly TimeSpan ProgressInterval = TimeSpan.FromMilliseconds(100);

    private readonly HttpClient _http;
    private readonly Uri? _manifestUri;
    private readonly Uri? _signatureUri;
    private readonly byte[]? _trustedKey;
    private readonly object _verifier = new();
    private bool _disposed;

    public UpdateClient(UpdateFeed feed, HttpMessageHandler? handler = null)
    {
        _manifestUri = feed.ManifestUri;
        _signatureUri = feed.SignatureUri;
        _trustedKey = feed.TrustedPublicKeySpki?.ToArray();
        ManualDownloadUri = SignedManifest.IsSafeHttps(feed.ManualDownloadUri) ? feed.ManualDownloadUri : null;
        _http = new HttpClient(handler ?? new HttpClientHandler
        {
            AllowAutoRedirect = false,
            AutomaticDecompression = DecompressionMethods.None,
            UseCookies = false
        }) { Timeout = Timeout.InfiniteTimeSpan };
    }

    public Uri? ManualDownloadUri { get; }

    public async Task<UpdateCheckResult> CheckAsync(string currentVersion, UpdateChannel channel,
        CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        cancellationToken.ThrowIfCancellationRequested();
        if (channel is not (UpdateChannel.Stable or UpdateChannel.Beta)) throw new ArgumentOutOfRangeException(nameof(channel));
        var installed = SemanticVersion.Parse(currentVersion);
        if (_trustedKey is not { Length: > 0 } || _manifestUri is null || _signatureUri is null)
            return new(UpdateCheckStatus.ManualOnly, null, ManualDownloadUri);
        if (!SignedManifest.IsSafeHttps(_manifestUri) || !SignedManifest.IsSafeHttps(_signatureUri))
            throw new UpdateVerificationException("The update feed must use safe HTTPS addresses.");

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(CheckTimeout);
        try
        {
            var manifest = await ReadMetadataAsync(_manifestUri, SignedManifest.MaxManifestBytes, timeout.Token).ConfigureAwait(false);
            var signature = await ReadMetadataAsync(_signatureUri, SignedManifest.MaxSignatureBytes, timeout.Token).ConfigureAwait(false);
            var release = SignedManifest.Verify(manifest, signature, _trustedKey, channel, _verifier);
            timeout.Token.ThrowIfCancellationRequested();
            return release.SemanticVersion.CompareTo(installed) > 0
                ? new(UpdateCheckStatus.Available, release, ManualDownloadUri)
                : new(UpdateCheckStatus.UpToDate, null, ManualDownloadUri);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new IOException("The update check timed out.");
        }
    }

    public async Task<string> StageAsync(VerifiedUpdate release, string stagingDirectory,
        IProgress<UpdateProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        RequireVerifiedRelease(release);
        cancellationToken.ThrowIfCancellationRequested();
        var directory = new DirectoryInfo(Path.GetFullPath(stagingDirectory));
        RejectReparseDirectories(directory);
        directory.Create();
        RejectReparseDirectories(directory);
        var final = Path.Combine(directory.FullName, release.FileName);
        if (File.Exists(final) || Directory.Exists(final)) throw new IOException("The installer destination already exists.");
        var temporary = Path.Combine(directory.FullName, $".kesila-update-{Guid.NewGuid():N}.partial");

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(DownloadTimeout);
        var created = false;
        try
        {
            using var response = await GetResponseAsync(release.ArtifactUri, timeout.Token).ConfigureAwait(false);
            if (response.Content.Headers.ContentLength is { } length && length != release.SizeBytes)
                throw new UpdateVerificationException("The installer response does not match its signed size.");
            await using var source = await response.Content.ReadAsStreamAsync(timeout.Token).ConfigureAwait(false);
            await using (var file = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                BufferSize, FileOptions.Asynchronous | FileOptions.SequentialScan))
            {
                created = true;
                await CopyInstallerAsync(source, file, release, progress, timeout.Token).ConfigureAwait(false);
                await file.FlushAsync(timeout.Token).ConfigureAwait(false);
            }
            timeout.Token.ThrowIfCancellationRequested();
            File.Move(temporary, final, overwrite: false);
            created = false;
            return final;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new IOException("The installer download timed out.");
        }
        finally
        {
            if (created) File.Delete(temporary);
        }
    }

    public async Task VerifyStagedAsync(VerifiedUpdate release, string path, CancellationToken cancellationToken = default)
    {
        await using var verified = await OpenVerifiedStagedAsync(release, path, cancellationToken).ConfigureAwait(false);
    }

    // Keep this handle open through the caller's explicit execution request to deny in-place replacement on Windows.
    public async Task<FileStream> OpenVerifiedStagedAsync(VerifiedUpdate release, string path,
        CancellationToken cancellationToken = default)
    {
        RequireVerifiedRelease(release);
        cancellationToken.ThrowIfCancellationRequested();
        var fullPath = Path.GetFullPath(path);
        if (Path.GetFileName(fullPath) != release.FileName)
            throw new UpdateVerificationException("The staged installer path is invalid.");
        RejectReparseDirectories(new DirectoryInfo(Path.GetDirectoryName(fullPath)!));
        if ((File.GetAttributes(fullPath) & (FileAttributes.ReparsePoint | FileAttributes.Directory)) != 0)
            throw new UpdateVerificationException("The staged installer path is invalid.");

        var file = new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.Read,
            BufferSize, FileOptions.Asynchronous | FileOptions.SequentialScan);
        try
        {
            if (file.Length != release.SizeBytes) throw new UpdateVerificationException("The staged installer length changed.");
            var digest = await SHA256.HashDataAsync(file, cancellationToken).ConfigureAwait(false);
            if (!CryptographicOperations.FixedTimeEquals(digest, release.Digest))
                throw new UpdateVerificationException("The staged installer checksum changed.");
            cancellationToken.ThrowIfCancellationRequested();
            file.Position = 0;
            return file;
        }
        catch
        {
            await file.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    public void Dispose()
    {
        _disposed = true;
        _http.Dispose();
    }

    private void RequireVerifiedRelease(VerifiedUpdate release)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(release);
        if (!ReferenceEquals(release.Verifier, _verifier))
            throw new UpdateVerificationException("The release was not verified with the current update configuration.");
    }

    private static void RejectReparseDirectories(DirectoryInfo directory)
    {
        for (DirectoryInfo? ancestor = directory; ancestor is not null; ancestor = ancestor.Parent)
            if (ancestor.Exists && (ancestor.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new IOException("The installer staging path contains a redirected directory.");
    }

    private static async Task CopyInstallerAsync(Stream source, Stream output, VerifiedUpdate release,
        IProgress<UpdateProgress>? progress, CancellationToken cancellationToken)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = new byte[BufferSize];
        long total = 0;
        var lastProgress = Stopwatch.GetTimestamp();
        progress?.Report(new(0, release.SizeBytes));
        int count;
        while ((count = await source.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) != 0)
        {
            total += count;
            if (total > release.SizeBytes) throw new UpdateVerificationException("The installer exceeds its signed size.");
            hash.AppendData(buffer, 0, count);
            await output.WriteAsync(buffer.AsMemory(0, count), cancellationToken).ConfigureAwait(false);
            if (progress is not null && total < release.SizeBytes && Stopwatch.GetElapsedTime(lastProgress) >= ProgressInterval)
            {
                progress.Report(new(total, release.SizeBytes));
                lastProgress = Stopwatch.GetTimestamp();
            }
        }
        if (total != release.SizeBytes || !CryptographicOperations.FixedTimeEquals(hash.GetHashAndReset(), release.Digest))
            throw new UpdateVerificationException("The installer does not match its signed length and checksum.");
        progress?.Report(new(total, release.SizeBytes));
    }

    private async Task<byte[]> ReadMetadataAsync(Uri uri, int maximum, CancellationToken cancellationToken)
    {
        using var response = await GetResponseAsync(uri, cancellationToken).ConfigureAwait(false);
        if (response.Content.Headers.ContentLength > maximum)
            throw new UpdateVerificationException("The update metadata response is too large.");
        await using var source = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        using var payload = new MemoryStream();
        var buffer = new byte[8192];
        int count;
        while ((count = await source.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) != 0)
        {
            if (payload.Length + count > maximum) throw new UpdateVerificationException("The update metadata response is too large.");
            payload.Write(buffer, 0, count);
        }
        return payload.ToArray();
    }

    private async Task<HttpResponseMessage> GetResponseAsync(Uri uri, CancellationToken cancellationToken)
    {
        if (!SignedManifest.IsSafeHttps(uri)) throw new UpdateVerificationException("The update address must be safe HTTPS.");
        HttpResponseMessage response;
        try { response = await _http.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false); }
        catch (HttpRequestException) { throw new IOException("The update service could not be reached."); }

        if (response.StatusCode == HttpStatusCode.OK &&
            (response.RequestMessage?.RequestUri is not { } requested || requested == uri) &&
            response.Content.Headers.ContentEncoding.All(encoding => encoding.Equals("identity", StringComparison.OrdinalIgnoreCase)))
            return response;

        response.Dispose();
        throw new UpdateVerificationException("The update service returned an unexpected response.");
    }
}
