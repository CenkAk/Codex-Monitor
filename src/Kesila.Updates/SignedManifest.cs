using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Kesila.Updates;

internal static class SignedManifest
{
    public const int MaxManifestBytes = 64 * 1024;
    public const int MaxSignatureBytes = 4 * 1024;
    private const int MaxReleaseNotesLength = 16 * 1024;
    private const long MaxArtifactBytes = 512L * 1024 * 1024;
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    public static VerifiedUpdate Verify(byte[] manifest, byte[] signatureFile, byte[] trustedKey, UpdateChannel expectedChannel,
        object verifier)
    {
        VerifySignature(manifest, signatureFile, trustedKey);
        try
        {
            _ = StrictUtf8.GetCharCount(manifest);
            using var document = JsonDocument.Parse(manifest, new JsonDocumentOptions { MaxDepth = 8 });
            var root = ReadObject(document.RootElement, "schemaVersion", "channel", "version", "releaseNotes", "releaseNotesUrl", "artifact");
            if (!root.TryGetValue("schemaVersion", out var schema) || !ReadInteger(schema, out var versionNumber) || versionNumber != 1)
                throw new UpdateVerificationException("The update manifest schema is unsupported.");

            var channel = ReadString(root, "channel") switch
            {
                "stable" => UpdateChannel.Stable,
                "beta" => UpdateChannel.Beta,
                _ => throw new UpdateVerificationException("The update manifest channel is invalid.")
            };
            if (channel != expectedChannel) throw new UpdateVerificationException("The update manifest belongs to a different channel.");
            if (!SemanticVersion.TryParse(ReadString(root, "version"), out var version) ||
                channel == UpdateChannel.Stable && version.IsPrerelease)
                throw new UpdateVerificationException("The update manifest version is invalid for its channel.");

            var releaseNotes = ReadString(root, "releaseNotes");
            if (releaseNotes.Length > MaxReleaseNotesLength || releaseNotes.Any(c => char.IsControl(c) && c is not ('\r' or '\n' or '\t')))
                throw new UpdateVerificationException("The update release notes are invalid.");
            var notesUri = root.ContainsKey("releaseNotesUrl") ? ReadUri(root, "releaseNotesUrl") : null;

            if (!root.TryGetValue("artifact", out var file)) throw InvalidFields();
            var artifact = ReadObject(file, "name", "url", "sizeBytes", "sha256");
            var name = ReadString(artifact, "name");
            if (name.Length > 200 || name != $"Kesila-Codex-Monitor-v{version}-win-x64-Setup.exe")
                throw new UpdateVerificationException("The update installer filename is invalid.");
            var download = ReadUri(artifact, "url");
            if (download.Segments[^1] != name)
                throw new UpdateVerificationException("The update download address does not name the signed installer.");
            if (!artifact.TryGetValue("sizeBytes", out var sizeField) || !ReadInteger(sizeField, out var size) || size is <= 0 or > MaxArtifactBytes)
                throw new UpdateVerificationException("The signed installer size is invalid.");
            var hex = ReadString(artifact, "sha256");
            if (hex.Length != 64 || !hex.All(char.IsAsciiHexDigit))
                throw new UpdateVerificationException("The signed installer checksum is invalid.");

            return new(verifier, version, channel, name, download, size, Convert.FromHexString(hex), releaseNotes, notesUri);
        }
        // The JSON reader defers decoding escaped strings until their values are accessed.
        catch (Exception error) when (error is JsonException or DecoderFallbackException or InvalidOperationException)
        {
            throw new UpdateVerificationException("The signed update manifest is not valid JSON.");
        }
    }

    private static void VerifySignature(byte[] manifest, byte[] signatureFile, byte[] trustedKey)
    {
        try
        {
            var signature = Convert.FromBase64String(Encoding.ASCII.GetString(signatureFile));
            using var rsa = RSA.Create();
            rsa.ImportSubjectPublicKeyInfo(trustedKey, out var consumed);
            if (consumed == trustedKey.Length && rsa.KeySize is >= 2048 and <= 8192 && signature.Length == rsa.KeySize / 8 &&
                rsa.VerifyData(manifest, signature, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1)) return;
        }
        catch (FormatException) { }
        catch (CryptographicException) { }
        throw new UpdateVerificationException("The update manifest signature is missing or untrusted.");
    }

    private static Dictionary<string, JsonElement> ReadObject(JsonElement element, params string[] names)
    {
        if (element.ValueKind != JsonValueKind.Object) throw InvalidFields();
        var result = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        foreach (var property in element.EnumerateObject())
            if (!names.Contains(property.Name, StringComparer.Ordinal) || !result.TryAdd(property.Name, property.Value)) throw InvalidFields();
        return result;
    }

    private static bool ReadInteger(JsonElement element, out long value)
    {
        value = 0;
        return element.ValueKind == JsonValueKind.Number && element.TryGetInt64(out value);
    }

    private static string ReadString(Dictionary<string, JsonElement> fields, string name) =>
        fields.TryGetValue(name, out var element) && element.ValueKind == JsonValueKind.String
            ? element.GetString()! : throw InvalidFields();

    private static Uri ReadUri(Dictionary<string, JsonElement> fields, string name) =>
        Uri.TryCreate(ReadString(fields, name), UriKind.Absolute, out var uri) && IsSafeHttps(uri)
            ? uri : throw new UpdateVerificationException("The update manifest contains an invalid HTTPS address.");

    public static bool IsSafeHttps(Uri? uri) => uri is { IsAbsoluteUri: true } && uri.Scheme == Uri.UriSchemeHttps &&
        uri.Host.Length != 0 && uri.UserInfo.Length == 0 && uri.Fragment.Length == 0 &&
        !uri.OriginalString.Any(c => c == '\\' || char.IsWhiteSpace(c) || char.IsControl(c));

    private static UpdateVerificationException InvalidFields() => new("The signed update manifest contains invalid fields.");
}
