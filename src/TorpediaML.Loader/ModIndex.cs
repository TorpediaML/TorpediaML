using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace TorpediaML;

/// <summary>
/// What the mod index lists for a release file, which the downloaded file must match.
/// </summary>
internal sealed record ListedFile(string Sha256, long Size);

/// <summary>
/// One entry of the requires list of a version in the mod index: a mod from <see cref="Lower"/> on and below
/// <see cref="Upper"/>, each null when the range is open there.
/// </summary>
internal sealed partial record ListedRequirement(string Id, Version? Lower, Version? Upper)
{
    private const string _version = @"((?:0|[1-9][0-9]{0,8})(?:\.(?:0|[1-9][0-9]{0,8})){2})";

    /// <summary>
    /// Reads <paramref name="text"/> when it is exactly as the index writes an entry: id, id >= X.Y.Z, id &lt; X.Y.Z or
    /// id >= X.Y.Z &lt; X.Y.Z. Otherwise null.
    /// </summary>
    public static ListedRequirement? Read(string? text) =>
        text is not null && Pattern().Match(text) is { Success: true } match
            ? new ListedRequirement(match.Groups[1].Value, Bound(match.Groups[2]), Bound(match.Groups[3]))
            : null;

    /// <summary>
    /// True when <paramref name="version"/> is in the range. A preview counts as the version it leads to, as the game
    /// knows only that version of it.
    /// </summary>
    public bool Accepts(string version) =>
        Version.TryParse(version.Split('-')[0], out Version? number) && (Lower is null || number >= Lower) && (Upper is null || number < Upper);

    public override string ToString() => Id + (Lower is null ? "" : $" >= {Lower}") + (Upper is null ? "" : $" < {Upper}");

    private static Version? Bound(Group group) => group.Success ? Version.Parse(group.Value) : null;

    [GeneratedRegex(@"\A([a-z][a-z0-9._-]{2,63})(?: >= " + _version + ")?(?: < " + _version + @")?\z")]
    private static partial Regex Pattern();
}

/// <summary>
/// The mod index, TorpediaML/TorpediaML-index on GitHub, which holds one JSON entry per listed mod with every version it
/// has released. All entries are read as one file from GitHub Pages, as raw.githubusercontent.com limits requests per
/// address.
/// </summary>
internal static partial class ModIndex
{
    private const string _url = "https://torpediaml.github.io/TorpediaML-index/index.json";

    // As unpacked, so a small compressed answer cannot fill memory either.
    private const long _maxIndexBytes = 64L * 1024 * 1024;

    // The entry format this reads. The index raises it only for a change that would mislead an older TorpediaML.
    private const int _specVersion = 1;

    private static readonly JsonSerializerOptions _json = new() { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };

    /// <summary>
    /// Returns a client for <see cref="FetchAll"/>, which asks for a compressed answer and refuses one that is too large.
    /// </summary>
    public static HttpClient CreateClient(TimeSpan timeout)
    {
        HttpClient http = Updater.CreateClient(redirects: true, timeout, DecompressionMethods.All);
        http.MaxResponseContentBufferSize = _maxIndexBytes;
        return http;
    }

    /// <summary>
    /// Returns the entry of every listed mod, by id, each as its own JSON.
    /// </summary>
    /// <exception cref="HttpRequestException">The index could not be reached, or what it answered is not the index.</exception>
    public static async Task<IReadOnlyDictionary<string, string>> FetchAll(HttpClient http)
    {
        try
        {
#if DEBUG
            if (TestHooks.IndexFile is string file)
            {
                return ReadAll(await File.ReadAllTextAsync(file));
            }
#endif
            return ReadAll(await http.GetStringAsync(_url));
        }
        // Not about one mod, so it is reported as the index not answering and no mod is judged by it.
        catch (InvalidDataException e)
        {
            throw new HttpRequestException(e.Message);
        }
    }

    /// <summary>
    /// Returns the entries in <paramref name="json"/>, the index's file of all entries, by id. An entry without an id of
    /// the form of a mod id is left out, and so is a second entry with an id. Each entry is checked only when
    /// <see cref="ReadEntry"/> reads it.
    /// </summary>
    /// <exception cref="InvalidDataException">The file is not a list of entries.</exception>
    internal static Dictionary<string, string> ReadAll(string json)
    {
        try
        {
            using JsonDocument document = JsonDocument.Parse(json);
            Dictionary<string, string> entries = new(StringComparer.Ordinal);
            foreach (JsonElement entry in document.RootElement.GetProperty("mods").EnumerateArray())
            {
                if (entry.ValueKind == JsonValueKind.Object && entry.TryGetProperty("id", out JsonElement id)
                    && id.ValueKind == JsonValueKind.String && IsId(id.GetString()!))
                {
                    entries.TryAdd(id.GetString()!, entry.GetRawText());
                }
            }
            return entries;
        }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            throw new InvalidDataException("the mod index cannot be read: " + e.Message);
        }
    }

    /// <summary>
    /// Returns a lookup of the entry of a mod id, null when the index does not list it, that asks <paramref name="fetch"/>
    /// for the whole index once, when it is first used.
    /// </summary>
    internal static Func<string, Task<string?>> Lookup(Func<Task<IReadOnlyDictionary<string, string>>> fetch)
    {
        Lazy<Task<IReadOnlyDictionary<string, string>>> all = new(fetch);
        return async id => (await all.Value).GetValueOrDefault(id);
    }

    /// <summary>
    /// Returns the update that <paramref name="json"/>, the index entry of <paramref name="mod"/>, offers: its highest
    /// version that is not yanked, that <see cref="Updater.Offers"/> offers and that <paramref name="fits"/>, when given,
    /// accepts. Null when there is none. Fields this does not know are ignored.
    /// </summary>
    /// <exception cref="InvalidDataException">The entry cannot be read, has a format this does not read, is another mod's,
    /// or lists the version with a file that is not a release download of the entry's repository or without a hash and
    /// size.</exception>
    internal static ModUpdate? Read(string json, UpdatableMod mod, ReleaseVersion installed, bool preview, Func<string, bool>? fits = null)
    {
        Entry entry = ReadEntry(json, mod.Id);
        Listed? latest = entry.Versions?
            .Where(listed => !listed.Yanked && listed.Version is not null && Updater.Offers(listed.Version, installed, preview, skipped: null)
                && fits?.Invoke(listed.Version) != false)
            .MaxBy(listed => Updater.ParseTag(listed.Version!, preview: true));
        return latest is null ? null : Offer(entry, latest, mod.Id, mod.Version, mod.Named);
    }

    /// <summary>
    /// Returns the versions of <paramref name="entry"/> that are not yanked, highest first, previews included when
    /// <paramref name="preview"/> is true.
    /// </summary>
    internal static IEnumerable<Listed> Candidates(Entry entry, bool preview) =>
        (entry.Versions ?? [])
            .Where(listed => !listed.Yanked && listed.Version is not null && Updater.ParseTag(listed.Version, preview) is not null)
            .OrderByDescending(listed => Updater.ParseTag(listed.Version!, preview: true));

    /// <summary>
    /// Returns the mods that <paramref name="listed"/> requires, or null when an entry of its list is not written as the
    /// index writes one.
    /// </summary>
    internal static List<ListedRequirement>? Requirements(Listed listed)
    {
        List<ListedRequirement> requirements = [];
        foreach (string? text in listed.Requires ?? [])
        {
            if (ListedRequirement.Read(text) is not ListedRequirement requirement)
            {
                return null;
            }
            requirements.Add(requirement);
        }
        return requirements;
    }

    /// <summary>
    /// True when <paramref name="id"/> has the form of a mod id. Only such an id is read from the index, as it names the
    /// folder a mod is staged in and installed to.
    /// </summary>
    internal static bool IsId(string id) => IdPattern().IsMatch(id);

    /// <summary>
    /// Returns <paramref name="json"/> as the index entry of the mod <paramref name="id"/>.
    /// </summary>
    /// <exception cref="InvalidDataException">The entry cannot be read, has a format this does not read, or is another
    /// mod's.</exception>
    internal static Entry ReadEntry(string json, string id)
    {
        Entry? entry;
        try
        {
            using JsonDocument document = JsonDocument.Parse(json);
            // Read on its own first, as a newer format may not fit the types below.
            int spec = document.RootElement.GetProperty("spec_version").GetInt32();
            if (spec != _specVersion)
            {
                throw new InvalidDataException($"its index entry has format {spec} and this TorpediaML reads {_specVersion}; update TorpediaML");
            }
            entry = document.Deserialize<Entry>(_json);
        }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
        {
            throw new InvalidDataException("its index entry cannot be read: " + e.Message);
        }
        if (entry?.Id != id)
        {
            throw new InvalidDataException($"its index entry is for the mod {entry?.Id}");
        }
        return entry;
    }

    /// <summary>
    /// Returns <paramref name="latest"/> of <paramref name="entry"/> as an update of the mod <paramref name="id"/>.
    /// </summary>
    /// <exception cref="InvalidDataException">Its file is not a release download of the entry's repository, or it has no
    /// hash and size.</exception>
    internal static ModUpdate Offer(Entry entry, Listed latest, string id, string installed, string? named)
    {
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
            id,
            installed,
            latest.Version!,
            $"{repo}/releases/tag/{download.Groups[1].Value}",
            latest.DownloadUrl,
            null,
            new ListedFile(latest.Sha256, latest.Size),
            // GitHub reads owner and repository names without regard to case.
            string.Equals(named, repo, StringComparison.OrdinalIgnoreCase) ? null : named);
    }

    [GeneratedRegex(@"^[a-z][a-z0-9._-]{2,63}\z")]
    private static partial Regex IdPattern();

    // The tag may hold slashes. No segment may be . or .., or the address would lead out of the repository.
    [GeneratedRegex(@"^/releases/download/((?:(?!\.{1,2}/)[A-Za-z0-9._+@-]+/)*(?!\.{1,2}/)[A-Za-z0-9._+@-]+)/[A-Za-z0-9._+@-]+\.zip\z")]
    private static partial Regex DownloadPattern();

    internal sealed record Entry(string? Id, string? Repository, IReadOnlyList<Listed>? Versions);

    internal sealed record Listed(string? Version, string? DownloadUrl, string? Sha256, long Size, bool Yanked, IReadOnlyList<string?>? Requires = null);
}
