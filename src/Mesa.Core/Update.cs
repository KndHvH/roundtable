using System.Text.Json;
namespace Mesa.Core;

/// <summary>A newer version that can be installed.</summary>
/// <param name="Sha256">What the installer must add up to, in lower case.</param>
public record Update(Version Version, string Url, string Sha256, long Size)
{
    const string Repository = "KndHvH/roundtable";
    public const string LatestUrl = $"https://api.github.com/repos/{Repository}/releases/latest";
    const string Downloads = $"https://github.com/{Repository}/releases/download/", Digest = "sha256:";

    /// <summary>Reads GitHub's answer about the latest release. Null when it is not newer or not complete.</summary>
    public static Update? Newer(string json, Version current)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var release = doc.RootElement;
            if (release.GetProperty("draft").GetBoolean() || release.GetProperty("prerelease").GetBoolean()) return null;
            if (!Version.TryParse(release.GetProperty("tag_name").GetString()?.TrimStart('v'), out var version) || Full(version) <= Full(current)) return null;
            foreach (var asset in release.GetProperty("assets").EnumerateArray())
            {
                if (asset.GetProperty("name").GetString() != $"Roundtable-Setup-{version}.exe") continue;
                string url = asset.GetProperty("browser_download_url").GetString() ?? "", digest = asset.GetProperty("digest").GetString() ?? "";
                if (!url.StartsWith(Downloads, StringComparison.Ordinal) || !digest.StartsWith(Digest, StringComparison.Ordinal)) return null;
                return new(version, url, digest[Digest.Length..].ToLowerInvariant(), asset.GetProperty("size").GetInt64());
            }
        }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException or FormatException) { }
        return null;
    }
    // 1.1 and 1.1.0.0 are the same version.
    static Version Full(Version v) => new(v.Major, v.Minor, Math.Max(0, v.Build), Math.Max(0, v.Revision));
}
