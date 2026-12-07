namespace Kesila.Updates;

public enum UpdateChannel { Stable, Beta }
public enum UpdateCheckStatus { ManualOnly, UpToDate, Available }

public sealed record UpdateFeed(Uri? ManifestUri, Uri? SignatureUri, Uri? ManualDownloadUri,
    byte[]? TrustedPublicKeySpki = null);

public sealed record UpdateCheckResult(UpdateCheckStatus Status, VerifiedUpdate? Release, Uri? ManualDownloadUri);
public sealed record UpdateProgress(long BytesReceived, long TotalBytes);

public sealed class UpdateVerificationException(string message) : IOException(message);

public sealed class VerifiedUpdate
{
    internal VerifiedUpdate(object verifier, SemanticVersion version, UpdateChannel channel, string fileName,
        Uri artifactUri, long sizeBytes, byte[] digest, string releaseNotes, Uri? releaseNotesUri)
    {
        Verifier = verifier;
        SemanticVersion = version;
        Channel = channel;
        FileName = fileName;
        ArtifactUri = artifactUri;
        SizeBytes = sizeBytes;
        Digest = digest;
        ReleaseNotes = releaseNotes;
        ReleaseNotesUri = releaseNotesUri;
    }

    public string Version => SemanticVersion.ToString();
    public UpdateChannel Channel { get; }
    public string FileName { get; }
    public long SizeBytes { get; }
    public string ReleaseNotes { get; }
    public Uri? ReleaseNotesUri { get; }

    internal object Verifier { get; }
    internal SemanticVersion SemanticVersion { get; }
    internal Uri ArtifactUri { get; }
    internal byte[] Digest { get; }
}
