using System.Text.Json;

namespace OpenBoardView.Core;

public sealed record Release(Version Version, string Url);

/// <summary>Asks GitHub for the newest published release. Drafts and pre-releases are not offered.</summary>
public static class UpdateCheck
{
    public const string ReleasesPage = "https://github.com/LokiAnomaly/OpenBoardView.NET/releases";
    private const string Latest = "https://api.github.com/repos/LokiAnomaly/OpenBoardView.NET/releases/latest";

    /// <summary>Null when nothing has been released yet.</summary>
    public static async Task<Release?> LatestAsync()
    {
        using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
        // GitHub refuses requests without a user agent.
        client.DefaultRequestHeaders.UserAgent.ParseAdd("OpenBoardView.NET");
        client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        using var response = await client.GetAsync(Latest);
        if (response.StatusCode == System.Net.HttpStatusCode.NotFound) return null;
        response.EnsureSuccessStatusCode();
        return Parse(await response.Content.ReadAsStringAsync());
    }

    /// <summary>Reads GitHub's answer. Throws InvalidDataException when the tag is not a version.</summary>
    public static Release Parse(string json)
    {
        using var document = JsonDocument.Parse(json);
        var tag = document.RootElement.GetProperty("tag_name").GetString() ?? "";
        if (!Version.TryParse(tag.TrimStart('v', 'V').Split('-', '+')[0], out var version))
            throw new InvalidDataException($"The release tag \"{tag}\" is not a version number.");
        var url = document.RootElement.TryGetProperty("html_url", out var page) ? page.GetString() : null;
        // Only ever open a page of this project.
        if (url is null || !url.StartsWith(ReleasesPage + "/", StringComparison.Ordinal)) url = ReleasesPage;
        // "1.0" and "1.0.0" are the same release.
        return new Release(new Version(version.Major, version.Minor, Math.Max(version.Build, 0)), url);
    }
}
