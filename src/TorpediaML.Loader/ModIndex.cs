using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace TorpediaML;

/// <summary>
/// What the mod index lists for a release file, which the downloaded file must match.
/// </summary>
internal sealed record ListedFile(string Sha256, long Size);

/// <summary>
/// The mod index, TorpediaML/TorpediaML-index on GitHub, which holds one JSON entry per listed mod with every version it
/// has released. It is read from GitHub Pages, as raw.githubusercontent.com limits requests per address.
/// </summary>
internal static partial class ModIndex
{
    private const string _root = "https://torpediaml.github.io/TorpediaML-index/mods";

    // The entry format this reads. The index raises it only for a change that would mislead an older TorpediaML.
    private const int _specVersion = 1;

    private static readonly JsonSerializerOptions _json = new() { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };

    internal static string EntryUrl(string id) => $"{_root}/{id[0]}/{id}.json";

    /// <summary>
    /// Returns a client for <see cref="Fetch"/>. Requests made at once share one HTTP/2 connection, so many mods do not
    /// open as many connections.
    /// </summary>
    public static HttpClient CreateClient(TimeSpan timeout)
    {
        HttpClient http = Updater.CreateClient(redirects: true, timeout);
        http.DefaultRequestVersion = HttpVersion.Version20;
        return http;
    }

    /// <summary>
    /// Returns the entry of the mod <paramref name="id"/>, or null when the index does not list it.
    /// </summary>
    public static async Task<string?> Fetch(HttpClient http, string id)
    {
        using HttpResponseMessage response = await http.GetAsync(EntryUrl(id));
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadAsStringAsync();
    }

    /// <summary>
    /// Returns the update that <paramref name="json"/>, the index entry of <paramref name="mod"/>, offers: its highest
    /// version that is not yanked and that <see cref="Updater.Offers"/> offers. Null when there is none. Fields this does
    /// not know are ignored.
    /// </summary>
    /// <exception cref="InvalidDataException">The entry has a format this does not read, is another mod's, or lists the
    /// version with a file that is not a release download of the entry's repository or without a hash and size.</exception>
    internal static ModUpdate? Read(string json, UpdatableMod mod, ReleaseVersion installed, bool preview)
    {
        using JsonDocument document = JsonDocument.Parse(json);
        // Read on its own first, as a newer format may not fit the types below.
        int spec = document.RootElement.GetProperty("spec_version").GetInt32();
        if (spec != _specVersion)
        {
            throw new InvalidDataException($"its index entry has format {spec} and this TorpediaML reads {_specVersion}; update TorpediaML");
        }
        Entry? entry = document.Deserialize<Entry>(_json);
        if (entry?.Id != mod.Id)
        {
            throw new InvalidDataException($"its index entry is for the mod {entry?.Id}");
        }
        Listed? latest = entry.Versions?
            .Where(listed => !listed.Yanked && listed.Version is not null && Updater.Offers(listed.Version, installed, preview, skipped: null))
            .MaxBy(listed => Updater.ParseTag(listed.Version!, preview: true));
        if (latest is null)
        {
            return null;
        }
        if (entry.Repository is null || GitHubSource.Repo(entry.Repository) is not string repo
            || latest.DownloadUrl?.StartsWith(repo, StringComparison.Ordinal) != true
            || DownloadPattern().Match(latest.DownloadUrl[repo.Length..]) is not { Success: true } download)
        {
            throw new InvalidDataException($"the index lists {latest.Version} at {latest.DownloadUrl}, which is not a release download of {entry.Repository}");
        }
        if (latest.Sha256 is null || latest.Size <= 0)
        {
            throw new InvalidDataException($"the index lists {latest.Version} without a hash and size");
        }
        return new ModUpdate(
            mod.Id,
            mod.Version,
            latest.Version!,
            $"{repo}/releases/tag/{download.Groups[1].Value}",
            latest.DownloadUrl,
            null,
            new ListedFile(latest.Sha256, latest.Size),
            // GitHub reads owner and repository names without regard to case.
            string.Equals(mod.Named, repo, StringComparison.OrdinalIgnoreCase) ? null : mod.Named);
    }

    // The tag may hold slashes. No segment may be . or .., or the address would lead out of the repository.
    [GeneratedRegex(@"^/releases/download/((?:(?!\.{1,2}/)[A-Za-z0-9._+@-]+/)*(?!\.{1,2}/)[A-Za-z0-9._+@-]+)/[A-Za-z0-9._+@-]+\.zip\z")]
    private static partial Regex DownloadPattern();

    private sealed record Entry(string? Id, string? Repository, IReadOnlyList<Listed>? Versions);

    private sealed record Listed(string? Version, string? DownloadUrl, string? Sha256, long Size, bool Yanked);
}
