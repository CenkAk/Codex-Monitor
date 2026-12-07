using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Kesila.Updates;

CheckVersionOrdering();
await CheckMetadataAsync();
await CheckStagingAsync();
Console.WriteLine("Signed update checks passed.");

static void CheckVersionOrdering()
{
    string[] order = ["1.0.0-alpha", "1.0.0-alpha.1", "1.0.0-alpha.beta", "1.0.0-beta",
        "1.0.0-beta.2", "1.0.0-beta.11", "1.0.0-rc.1", "1.0.0", "1.0.1"];
    for (var index = 1; index < order.Length; index++)
        Check(SemanticVersion.Parse(order[index - 1]).CompareTo(SemanticVersion.Parse(order[index])) < 0, "SemVer precedence");
    Check(SemanticVersion.Parse("1.2.3+local.001").CompareTo(SemanticVersion.Parse("1.2.3+release")) == 0,
        "Build metadata has no precedence");
    Check(SemanticVersion.Parse("999999999999999999999.0.0").CompareTo(SemanticVersion.Parse("9.0.0")) > 0,
        "Semantic version comparison does not overflow");
    foreach (var malformed in new[] { "v1.2.3", "1.2", "1.02.3", "1.2.3-alpha.01", "1.2.3-", "1.2.3+a..b", " 1.2.3", "1.2.3-é" })
        Check(!SemanticVersion.TryParse(malformed, out _), "Strict semantics reject " + malformed);
}

static async Task CheckMetadataAsync()
{
    using var signer = RSA.Create(2048);
    using var wrongKey = RSA.Create(2048);
    var transport = new Transport();
    var bytes = Encoding.UTF8.GetBytes("fixture installer");
    var manifest = Manifest("0.7.1", "stable", bytes);
    transport.Feed(manifest, signer);
    using (var manual = new UpdateClient(new(Transport.ManifestUri, Transport.SignatureUri, Transport.ManualUri), transport))
    {
        var result = await manual.CheckAsync("0.7.0", UpdateChannel.Stable);
        Check(result.Status == UpdateCheckStatus.ManualOnly && result.Release is null && result.ManualDownloadUri == Transport.ManualUri &&
            transport.Requests == 0, "An unconfigured trust key only permits a manual HTTPS link and no network calls");
    }

    transport = new Transport();
    transport.Feed(manifest, signer);
    using (var client = new UpdateClient(new(Transport.ManifestUri, Transport.SignatureUri, Transport.ManualUri,
               signer.ExportSubjectPublicKeyInfo()), transport))
    {
        var available = await client.CheckAsync("0.7.0", UpdateChannel.Stable);
        Check(available is { Status: UpdateCheckStatus.Available, Release.Version: "0.7.1", Release.ReleaseNotes: "Fixture notes" },
            "A signed latest stable release is offered");
        Check((await client.CheckAsync("0.7.1+installed", UpdateChannel.Stable)).Status == UpdateCheckStatus.UpToDate,
            "Build metadata does not turn the installed version into an update");
        Check((await client.CheckAsync("0.9.0", UpdateChannel.Stable)) is { Status: UpdateCheckStatus.UpToDate, Release: null },
            "An older stable manifest cannot stage a downgrade");
        await RejectAsync(() => client.CheckAsync("0.7.0", UpdateChannel.Beta), "A signed manifest from the wrong channel must fail");

        transport.Feed(Manifest("0.7.2-beta.2", "beta", bytes), signer);
        Check((await client.CheckAsync("0.7.2-beta.1", UpdateChannel.Beta)).Release?.Version == "0.7.2-beta.2",
            "Beta channel follows prerelease precedence");
        Check((await client.CheckAsync("0.7.2", UpdateChannel.Beta)) is { Status: UpdateCheckStatus.UpToDate, Release: null },
            "A release cannot be downgraded to a beta of the same version");
        transport.Feed(Manifest("0.7.2-beta.2", "stable", bytes), signer);
        await RejectAsync(() => client.CheckAsync("0.7.0", UpdateChannel.Stable), "Stable rejects a prerelease");

        transport.Feed(manifest, wrongKey);
        await RejectAsync(() => client.CheckAsync("0.7.0", UpdateChannel.Stable), "A wrong signer cannot produce a release");
        transport.Feed([.. Encoding.UTF8.GetBytes("{\"schemaVersion\":1,"), .. manifest.AsSpan(1)], signer);
        await RejectAsync(() => client.CheckAsync("0.7.0", UpdateChannel.Stable), "Duplicate signed JSON members are rejected");
        transport.Feed(new byte[65 * 1024], signer);
        await RejectAsync(() => client.CheckAsync("0.7.0", UpdateChannel.Stable), "Oversized metadata is rejected");
        transport.ManifestHasUnknownLength = true;
        await RejectVerificationAsync(() => client.CheckAsync("0.7.0", UpdateChannel.Stable),
            "A streamed manifest without Content-Length is still bounded");
        transport.ManifestHasUnknownLength = false;
        transport.Feed(manifest, signer);
        transport.ManifestBytes = [.. manifest, (byte)' '];
        await RejectAsync(() => client.CheckAsync("0.7.0", UpdateChannel.Stable), "Changing even JSON whitespace invalidates detached signature");
        transport.SignatureBytes = [];
        await RejectAsync(() => client.CheckAsync("0.7.0", UpdateChannel.Stable), "Unsigned manifests cannot stage an installer");
        transport.SignatureBytes = "not a signature"u8.ToArray();
        await RejectVerificationAsync(() => client.CheckAsync("0.7.0", UpdateChannel.Stable), "Malformed signature encoding is refused");

        var json = Encoding.UTF8.GetString(manifest);
        foreach (var (bad, scenario) in new[]
        {
            (json[..^1], "Truncated signed JSON"),
            (json.Replace("\"schemaVersion\":1", "\"schemaVersion\":2", StringComparison.Ordinal), "Unsupported signed schema"),
            (json.Replace("Fixture notes", @"\uDEAD", StringComparison.Ordinal), "Invalid signed Unicode escape"),
            (json.Replace("\"sizeBytes\":" + bytes.Length, "\"sizeBytes\":0", StringComparison.Ordinal), "Invalid signed installer size"),
            (json.Replace("\"artifact\":{", "\"artifact\":{\"surprise\":1,", StringComparison.Ordinal), "Unexpected signed artifact field")
        })
        {
            transport.Feed(Encoding.UTF8.GetBytes(bad), signer);
            await RejectVerificationAsync(() => client.CheckAsync("0.7.0", UpdateChannel.Stable), scenario);
        }
        var notesOffset = json.IndexOf("Fixture notes", StringComparison.Ordinal);
        var invalidUtf8 = (byte[])manifest.Clone();
        invalidUtf8[notesOffset] = 0xff;
        transport.Feed(invalidUtf8, signer);
        await RejectVerificationAsync(() => client.CheckAsync("0.7.0", UpdateChannel.Stable), "Malformed UTF-8 is refused");

        transport.Feed(Manifest("0.7.1", "stable", bytes, name: "../setup.exe"), signer);
        await RejectAsync(() => client.CheckAsync("0.7.0", UpdateChannel.Stable), "Signed path traversal names still fail");
        transport.Feed(Manifest("0.7.1", "stable", bytes, url: "http://updates.example.test/setup.exe"), signer);
        await RejectAsync(() => client.CheckAsync("0.7.0", UpdateChannel.Stable), "Signed non-HTTPS downloads still fail");
        transport.Feed(Manifest("0.7.1", "stable", bytes, url: "https://user@updates.example.test/setup.exe"), signer);
        await RejectAsync(() => client.CheckAsync("0.7.0", UpdateChannel.Stable), "Signed credentials in URLs still fail");
        foreach (var url in new[]
        {
            "https://files.example.test/AnotherProduct.exe",
            Transport.ArtifactUri.AbsoluteUri + "#unexpected",
            Transport.ArtifactUri.AbsoluteUri.Replace(".exe", "%2fother.exe", StringComparison.Ordinal)
        })
        {
            transport.Feed(Manifest("0.7.1", "stable", bytes, url: url), signer);
            await RejectVerificationAsync(() => client.CheckAsync("0.7.0", UpdateChannel.Stable), "Unexpected signed installer address");
        }
        transport.Feed(manifest, signer);
        transport.ManifestContentEncoding = "gzip";
        await RejectVerificationAsync(() => client.CheckAsync("0.7.0", UpdateChannel.Stable),
            "Encoded responses are not accepted as literal signed bytes");
        transport.ManifestContentEncoding = null;
        transport.ManifestResponseRequest = new HttpRequestMessage(HttpMethod.Get, Transport.ArtifactUri);
        await RejectVerificationAsync(() => client.CheckAsync("0.7.0", UpdateChannel.Stable),
            "A successful response attributed to the wrong URL fails closed");
        transport.ManifestResponseRequest.Dispose();
        transport.ManifestResponseRequest = null;
        transport.ManifestRedirect = true;
        await RejectAsync(() => client.CheckAsync("0.7.0", UpdateChannel.Stable), "Redirect responses fail closed");
    }

    transport = new Transport();
    using var insecure = new UpdateClient(new(Transport.ManifestUri, new Uri("http://updates.example.test/signature"),
        new Uri("http://updates.example.test/downloads"), signer.ExportSubjectPublicKeyInfo()), transport);
    await RejectAsync(() => insecure.CheckAsync("0.7.0", UpdateChannel.Stable), "Insecure feed addresses fail before any request");
    Check(transport.Requests == 0 && insecure.ManualDownloadUri is null, "Unsafe configured URLs are never used");
}

static async Task CheckStagingAsync()
{
    using var signer = RSA.Create(2048);
    var bytes = new byte[200_000];
    RandomNumberGenerator.Fill(bytes);
    var transport = new Transport { ArtifactBytes = bytes };
    transport.Feed(Manifest("0.7.1", "stable", bytes), signer);
    using var client = new UpdateClient(new(Transport.ManifestUri, Transport.SignatureUri, Transport.ManualUri,
        signer.ExportSubjectPublicKeyInfo()), transport);
    var release = (await client.CheckAsync("0.7.0", UpdateChannel.Stable)).Release!;
    var root = Directory.CreateTempSubdirectory("kesila-update-test-").FullName;
    try
    {
        var destination = Path.Combine(root, release.FileName);
        await File.WriteAllTextAsync(destination, "pre-existing");
        await RejectAsync(() => client.StageAsync(release, root), "Staging cannot overwrite existing files");
        Check(await File.ReadAllTextAsync(destination) == "pre-existing", "Existing installer path remains untouched");
        File.Delete(destination);

        transport.ArtifactBytes = [.. bytes];
        transport.ArtifactBytes[0] ^= 0x80;
        await RejectAsync(() => client.StageAsync(release, root), "An installer with a wrong hash is rejected");
        Check(!Directory.EnumerateFiles(root).Any(), "Corrupt downloads leave no partial or final files");
        transport.ArtifactBytes = bytes[..^1];
        await RejectAsync(() => client.StageAsync(release, root), "A truncated download is rejected");
        transport.ArtifactBytes = [.. bytes, 0];
        await RejectVerificationAsync(() => client.StageAsync(release, root), "A download exceeding the signed size is rejected");
        transport.ArtifactBytes = bytes;

        using (var cancel = new CancellationTokenSource())
        {
            var canceled = false;
            try
            {
                await client.StageAsync(release, root, new InlineProgress(progress =>
                {
                    if (progress.BytesReceived > 0) cancel.Cancel();
                }), cancel.Token);
            }
            catch (OperationCanceledException) { canceled = true; }
            Check(canceled && !Directory.EnumerateFiles(root).Any(), "Cancel cleans staging and leaves no executable");
        }

        var updates = new List<UpdateProgress>();
        var staged = await client.StageAsync(release, root, new InlineProgress(updates.Add));
        Check(staged == destination && updates.Count >= 2 && updates[^1] == new UpdateProgress(bytes.Length, bytes.Length) &&
            updates.Zip(updates.Skip(1), (left, right) => left.BytesReceived <= right.BytesReceived).All(inOrder => inOrder),
            "Retry succeeds, and buffered progress is monotonic and reaches the signed length");
        await client.VerifyStagedAsync(release, staged);
        await using (var locked = await client.OpenVerifiedStagedAsync(release, staged))
        {
            Check(locked.Length == bytes.Length, "Reverified installer can remain locked until launch");
            if (OperatingSystem.IsWindows())
            {
                await RejectAsync(() => File.WriteAllTextAsync(staged, "tamper"), "Staged installer cannot be changed while held for launch");
                Check(locked.Position == 0, "A caller receives the verified file at its start");
            }
        }
        bytes[0] ^= 0x40;
        await File.WriteAllBytesAsync(staged, bytes);
        await RejectAsync(() => client.VerifyStagedAsync(release, staged), "Before-launch check detects later content tampering");
        using var foreign = new UpdateClient(new(null, null, Transport.ManualUri), new Transport());
        await RejectAsync(() => foreign.StageAsync(release, root), "Untrusted clients cannot stage another client's verified release");

        File.Delete(staged);
        bytes[0] ^= 0x40;
        var downloads = 0;
        var barrier = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        transport.BeforeArtifact = token =>
        {
            if (Interlocked.Increment(ref downloads) == 2) barrier.TrySetResult();
            return barrier.Task.WaitAsync(TimeSpan.FromSeconds(5), token);
        };
        async Task<bool> Attempt()
        {
            try { return await client.StageAsync(release, root) == destination; }
            catch (IOException) { return false; }
        }
        Check((await Task.WhenAll(Attempt(), Attempt())).Count(success => success) == 1 &&
            Directory.EnumerateFiles(root).SequenceEqual([destination]),
            "Concurrent staging has one atomic winner and leaves no partial downloads");
        await client.VerifyStagedAsync(release, destination);
    }
    finally
    {
        foreach (var file in Directory.EnumerateFiles(root)) File.Delete(file);
        Directory.Delete(root);
    }
}

static byte[] Manifest(string version, string channel, byte[] bytes, string? name = null, string? url = null) =>
    JsonSerializer.SerializeToUtf8Bytes(new
    {
        schemaVersion = 1, channel, version, releaseNotes = "Fixture notes",
        artifact = new
        {
            name = name ?? $"Kesila-Codex-Monitor-v{version}-win-x64-Setup.exe",
            url = url ?? $"https://files.example.test/Kesila-Codex-Monitor-v{version}-win-x64-Setup.exe", sizeBytes = bytes.LongLength,
            sha256 = Convert.ToHexString(SHA256.HashData(bytes))
        }
    });

static async Task RejectAsync(Func<Task> action, string scenario)
{
    try { await action(); }
    catch (IOException) { return; }
    throw new InvalidOperationException(scenario);
}

static async Task RejectVerificationAsync(Func<Task> action, string scenario)
{
    try { await action(); }
    catch (UpdateVerificationException) { return; }
    throw new InvalidOperationException(scenario);
}

static void Check(bool condition, string scenario)
{
    if (!condition) throw new InvalidOperationException(scenario);
}

internal sealed class InlineProgress(Action<UpdateProgress> report) : IProgress<UpdateProgress>
{
    public void Report(UpdateProgress value) => report(value);
}

internal sealed class Transport : HttpMessageHandler
{
    public static readonly Uri ManifestUri = new("https://updates.example.test/manifest.json");
    public static readonly Uri SignatureUri = new("https://updates.example.test/manifest.json.sig");
    public static readonly Uri ArtifactUri = new("https://files.example.test/Kesila-Codex-Monitor-v0.7.1-win-x64-Setup.exe");
    public static readonly Uri ManualUri = new("https://updates.example.test/downloads");
    public byte[] ManifestBytes { get; set; } = [];
    public byte[] SignatureBytes { get; set; } = [];
    public byte[] ArtifactBytes { get; set; } = [];
    public bool ManifestRedirect { get; set; }
    public bool ManifestHasUnknownLength { get; set; }
    public string? ManifestContentEncoding { get; set; }
    public HttpRequestMessage? ManifestResponseRequest { get; set; }
    public Func<CancellationToken, Task>? BeforeArtifact { get; set; }
    private int _requests;
    public int Requests => Volatile.Read(ref _requests);

    public void Feed(byte[] bytes, RSA signer)
    {
        ManifestBytes = bytes;
        SignatureBytes = Encoding.ASCII.GetBytes(Convert.ToBase64String(signer.SignData(bytes, HashAlgorithmName.SHA256,
            RSASignaturePadding.Pkcs1)) + "\n");
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Interlocked.Increment(ref _requests);
        if (request.RequestUri == ManifestUri && ManifestRedirect)
            return new(HttpStatusCode.Redirect) { RequestMessage = request, Headers = { Location = ArtifactUri } };
        if (request.RequestUri == ArtifactUri && BeforeArtifact is { } wait) await wait(cancellationToken);
        var isManifest = request.RequestUri == ManifestUri;
        var bytes = isManifest ? ManifestBytes : request.RequestUri == SignatureUri ? SignatureBytes : ArtifactBytes;
        HttpContent content = isManifest && ManifestHasUnknownLength ?
            new StreamContent(new NonSeekableStream(bytes)) : new ByteArrayContent(bytes);
        if (isManifest && ManifestContentEncoding is { } encoding) content.Headers.ContentEncoding.Add(encoding);
        return new(HttpStatusCode.OK) { RequestMessage = isManifest ? ManifestResponseRequest ?? request : request, Content = content };
    }

    private sealed class NonSeekableStream(byte[] bytes) : MemoryStream(bytes, writable: false)
    {
        public override bool CanSeek => false;
    }
}
