using System.Text.Json.Serialization;

namespace RVZStudio.Models;

/// <summary>
/// A downloadable asset attached to a GitHub release.
/// </summary>
public sealed class GitHubReleaseAsset
{
    /// <summary>Gets or sets the file name of the asset.</summary>
    [JsonPropertyName("name")]
    public string? Name { get; set; }

    /// <summary>Gets or sets the direct download URL of the asset.</summary>
    [JsonPropertyName("browser_download_url")]
    public string? BrowserDownloadUrl { get; set; }

    /// <summary>Gets or sets the asset size in bytes, or zero when GitHub did not report it.</summary>
    [JsonPropertyName("size")]
    public long Size { get; set; }
}
