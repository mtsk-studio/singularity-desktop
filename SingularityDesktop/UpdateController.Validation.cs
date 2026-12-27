using System.Text.Json;
using System.Text.RegularExpressions;

namespace SingularityDesktop;

internal sealed record ReleaseAsset(string Name, long Size, Uri Url, string? Digest);

internal sealed record AvailableRelease(
    Version Version,
    ReleaseAsset Installer,
    ReleaseAsset Checksums
);

internal sealed partial class UpdateController
{
    static Version NormalizeVersion(Version v) =>
        new(v.Major, v.Minor, Math.Max(0, v.Build), Math.Max(0, v.Revision));

    internal static bool TryVersion(string? tag, out Version version)
    {
        version = new Version(0, 0, 0, 0);
        if (
            tag == null
            || !Regex.IsMatch(
                tag,
                @"^v?[0-9]+\.[0-9]+(?:\.[0-9]+)?$",
                RegexOptions.CultureInvariant
            )
        )
            return false;
        if (!Version.TryParse(tag.TrimStart('v'), out var result))
            return false;
        version = NormalizeVersion(result);
        return true;
    }

    internal static AvailableRelease? ParseRelease(string json, Version installed)
    {
        using var doc = JsonDocument.Parse(json);
        var q = doc.RootElement;
        if (q.GetProperty("draft").GetBoolean() || q.GetProperty("prerelease").GetBoolean())
            return null;
        var tag = q.GetProperty("tag_name").GetString();
        if (!TryVersion(tag, out var v))
            throw new InvalidDataException("Invalid release version.");
        if (v <= NormalizeVersion(installed))
            return null;
        ReleaseAsset ReadAsset(string name)
        {
            var entries = q.GetProperty("assets")
                .EnumerateArray()
                .Where(a => a.GetProperty("name").GetString() == name)
                .ToArray();
            if (entries.Length != 1)
                throw new InvalidDataException("Release must contain exactly one " + name);
            var a = entries[0];
            var size = a.GetProperty("size").GetInt64();
            if (size <= 0 || size > (name == InstallerName ? MaxInstaller : 65536))
                throw new InvalidDataException("Unexpected release asset size.");
            var url = new Uri(a.GetProperty("browser_download_url").GetString()!, UriKind.Absolute);
            var expected =
                "https://github.com/" + Repository + "/releases/download/" + tag + "/" + name;
            if (!string.Equals(url.AbsoluteUri, expected, StringComparison.Ordinal))
                throw new InvalidDataException(
                    "Release asset is not from the official repository."
                );
            var digest =
                a.TryGetProperty("digest", out var d) && d.ValueKind == JsonValueKind.String
                    ? d.GetString()
                    : null;
            if (digest != null && !Regex.IsMatch(digest, @"^sha256:[a-fA-F0-9]{64}$"))
                throw new InvalidDataException("Invalid GitHub asset digest.");
            return new(name, size, url, digest);
        }
        return new(v, ReadAsset(InstallerName), ReadAsset(ChecksumName));
    }

    internal static string ParseChecksum(string text)
    {
        var matches = Regex.Matches(
            text,
            @"(?m)^([A-Fa-f0-9]{64})[ \t]+\*?Singularity-Setup\.exe[ \t]*\r?$"
        );
        if (matches.Count != 1)
            throw new InvalidDataException("Installer checksum missing or ambiguous.");
        return matches[0].Groups[1].Value.ToUpperInvariant();
    }

    internal static void VerifyDigest(string actual, string? digest)
    {
        if (digest != null && !actual.Equals(digest[7..], StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("GitHub asset digest mismatch.");
    }

    internal static AvailableRelease ValidateSnapshot(
        AvailableRelease? fresh,
        AvailableRelease? downloaded = null
    )
    {
        if (fresh is null)
            throw new InvalidDataException("No newer stable release is currently available.");
        if (fresh.Installer.Digest is null || fresh.Checksums.Digest is null)
            throw new InvalidDataException("GitHub asset hashes are unavailable. Retry later.");
        if (downloaded != null && fresh != downloaded)
            throw new InvalidDataException(
                "Release assets changed during download. Retry to fetch the latest files."
            );
        return fresh;
    }
}
