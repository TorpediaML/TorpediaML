using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;

namespace TorpediaML;

/// <summary>
/// An enabled mod whose mod.toml names the address it is released from, or opts in to the mod index, in which case
/// <see cref="Address"/> is null and <see cref="Named"/> is the address its mod.toml names, if any.
/// </summary>
internal sealed record UpdatableMod(string Id, string Version, string? Address, string? Named = null);

/// <summary>
/// A newer release of an installed mod. <see cref="ReleaseUrl"/> and <see cref="DownloadUrl"/> are built by the source
/// from the validated address, the mod id and the version tag, never from text the host returned. <see cref="Address"/>
/// is the update address in the installed mod.toml. For an update from the mod index, <see cref="Address"/> is null,
/// <see cref="File"/> is what the download must match, and the addresses are checked to be the listed repository's.
/// <see cref="Named"/> is the address the installed mod.toml names when the index lists the mod in another repository.
/// </summary>
internal sealed record ModUpdate(
    string Id, string Installed, string Latest, string ReleaseUrl, string DownloadUrl, string? Address, ListedFile? File = null, string? Named = null)
{
    /// <summary>
    /// The mods that require this mod, when it is listed because one of them cannot load as things are: this mod is not
    /// installed, is disabled, or is installed at a version outside a range. Null for an ordinary update.
    /// </summary>
    public IReadOnlyList<string>? RequiredBy { get; init; }

    /// <summary>
    /// The enabled mods that cannot load without this mod, directly or through the mods in <see cref="RequiredBy"/>.
    /// </summary>
    public IReadOnlyList<string>? Roots { get; init; }

    /// <summary>
    /// True when the mod is installed and disabled, and is to be enabled. With an empty <see cref="Latest"/> that is
    /// all there is to do.
    /// </summary>
    public bool Enable { get; init; }

    /// <summary>
    /// Why a mod in <see cref="RequiredBy"/>'s place cannot be put right. The addresses and <see cref="Latest"/> are
    /// then empty.
    /// </summary>
    public string? Unavailable { get; init; }

    /// <summary>
    /// True when the mod is not installed. <see cref="Installed"/> is then empty.
    /// </summary>
    public bool Added => RequiredBy is not null && Installed.Length == 0;

    /// <summary>
    /// True when <see cref="Latest"/> is below <see cref="Installed"/>: a release that replaces an installed preview, or
    /// a lower version that the mods requiring it accept.
    /// </summary>
    public bool GoBack => Installed.Length > 0 && Updater.ParseTag(Latest, preview: true) < Updater.ParseTag(Installed, preview: true);
}

/// <summary>
/// A host that mods are released from.
/// </summary>
internal interface IModUpdateSource
{
    /// <summary>
    /// True when <paramref name="address"/> is one this source requests. Only such an address is passed to the other members.
    /// </summary>
    bool Accepts(string address);

    /// <summary>
    /// The tag of the latest release or, when <paramref name="preview"/> is true, the highest tag among the recent
    /// releases and previews. Null when the host names none.
    /// </summary>
    Task<string?> LatestTag(string address, bool preview);

    /// <summary>
    /// The page of the release with <paramref name="tag"/>, a tag that has been parsed as a version.
    /// </summary>
    string ReleaseUrl(string address, string tag);

    /// <summary>
    /// The file of the release with <paramref name="tag"/> that holds the mod <paramref name="id"/>.
    /// </summary>
    string DownloadUrl(string address, string id, string tag);
}

/// <summary>
/// Releases on GitHub, for an address that is exactly https://github.com/&lt;owner&gt;/&lt;repo&gt;. The latest tag is read
/// from where github.com redirects the latest release page, and with previews from the repository's releases feed;
/// neither needs an API call.
/// </summary>
internal sealed partial class GitHubSource(TimeSpan timeout) : IModUpdateSource
{
    public bool Accepts(string address) => Repo(address) is not null;

    public async Task<string?> LatestTag(string address, bool preview)
    {
        if (preview)
        {
            return await Updater.FromFeed(Validated(address) + "/releases", timeout);
        }
        using HttpClient http = Updater.CreateClient(redirects: false, timeout);
        using HttpResponseMessage response = await http.GetAsync(Validated(address) + "/releases/latest");
        return Updater.TagFromLocation(response.Headers.Location);
    }

    public string ReleaseUrl(string address, string tag) => $"{Validated(address)}/releases/tag/{tag}";

    public string DownloadUrl(string address, string id, string tag) => $"{Validated(address)}/releases/download/{tag}/{id}-{tag}.zip";

    // The address rebuilt from its owner and repo, or null unless it is exactly https://github.com/<owner>/<repo>.
    internal static string? Repo(string address)
    {
        Match match = AddressPattern().Match(address);
        return match.Success && match.Groups[2].Value is not ("." or "..")
            ? $"https://github.com/{match.Groups[1].Value}/{match.Groups[2].Value}"
            : null;
    }

    private static string Validated(string address) =>
        Repo(address) ?? throw new ArgumentException($"{address} is not a GitHub repository address.", nameof(address));

    // A GitHub login is up to 39 letters, digits and dashes; a repository name is letters, digits, dot, dash and underscore.
    [GeneratedRegex(@"^https://github\.com/([A-Za-z0-9][A-Za-z0-9-]{0,38})/([A-Za-z0-9._-]{1,100})\z")]
    private static partial Regex AddressPattern();
}

/// <summary>
/// Checks, once per launch and in the background, each enabled mod that opts in to the mod index or names its repository
/// in mod.toml for a newer release, and lists the mods that have one in a game popup, from which the player updates them.
/// </summary>
internal static partial class ModUpdates
{
    // Found by the background check, waiting for the game's main thread to show them.
    private static List<ModUpdate>? _pending;

    // What the popup's install run reads: the game's scan of the Mods folder, the manifest entries and the mod folders.
    private static (object Scan, IEnumerable<(string Id, bool Enabled)> Manifest, IReadOnlyDictionary<string, string> Folders) _installed;

    // The check started at launch, which the boot waits for. Null when the check at start is off or taken.
    private static Task? _launchCheck;

    /// <summary>
    /// Starts the check on a background thread and returns at once. The check for updates at start is skipped when the
    /// player turned off <see cref="SettingsManager.CheckForModUpdates"/>; changing
    /// <see cref="SettingsManager.PreviewModUpdates"/> runs it either way. A mod that an enabled mod requires and that
    /// is not installed, is disabled or is at a version outside the range is looked up at start either way, as the mod
    /// that requires it does not load without it.
    /// </summary>
    /// <param name="manifest">The reconciled manifest entries.</param>
    /// <param name="folders">Mod folder by mod id.</param>
    /// <param name="scan">The game's scan of the Mods folder, read only when the player updates a mod.</param>
    public static void Start(IEnumerable<(string Id, bool Enabled)> manifest, IReadOnlyDictionary<string, string> folders, object scan)
    {
        _installed = (scan, manifest, folders);
        // The game may read its mod list more than once; the handler is kept to one.
        SettingsManager.PreviewModUpdates.Changed -= OnPreviewChanged;
        SettingsManager.PreviewModUpdates.Changed += OnPreviewChanged;
        if (!SettingsManager.CheckForModUpdates.Value)
        {
            LogFile.Write("mod update check is off in Settings > TorpediaML");
        }
        Volatile.Write(ref _launchCheck, Run(manifest, folders, launch: true, SettingsManager.CheckForModUpdates.Value));
    }

    /// <summary>
    /// Returns the check started at launch, once, or null when none was started.
    /// </summary>
    public static Task? TakeLaunchCheck() => Interlocked.Exchange(ref _launchCheck, null);

    /// <summary>
    /// Drops updates found and not yet shown.
    /// </summary>
    public static void DropPending() => Volatile.Write(ref _pending, null);

    private static void OnPreviewChanged(bool preview) => Run(_installed.Manifest, _installed.Folders, launch: false, checkUpdates: true);

    // Mods that are required and not met are looked up only at launch: later the manifest read at launch no longer
    // says which mods are enabled.
    private static Task Run(IEnumerable<(string Id, bool Enabled)> manifest, IReadOnlyDictionary<string, string> folders, bool launch, bool checkUpdates)
    {
        return Task.Run(async () =>
        {
            try
            {
                TimeSpan timeout = launch ? Updater.LaunchTimeout : Updater.CheckTimeout;
                using HttpClient http = ModIndex.CreateClient(timeout);
                Func<string, Task<string?>> index = ModIndex.Lookup(() => ModIndex.FetchAll(http));
                List<ModUpdate> updates = [];
                if (checkUpdates)
                {
                    List<UpdatableMod> mods = Find(manifest, folders);
                    updates = await Check(
                        mods, [new GitHubSource(timeout)], index, message => LogFile.Warn(message), SettingsManager.PreviewModUpdates.Value,
                        Fits(manifest));
                    LogFile.Write($"{updates.Count} of {mods.Count} mod(s) with an update address or in the mod index have an update");
                    foreach (ModUpdate update in updates)
                    {
                        LogFile.Write($"{update.Id} {update.Latest} is available, {update.Installed} is installed: {update.ReleaseUrl}");
                    }
                }
                if (launch)
                {
                    RequiredMods required = new(
                        GameMods.All(_installed.Scan),
                        new HashSet<string>(manifest.Where(entry => entry.Enabled).Select(entry => entry.Id)),
                        id => Updatable(id, folders, log: null) is { Address: null } mod ? mod : null,
                        index,
                        GameMods.ParseVersion,
                        message => LogFile.Warn(message),
                        SettingsManager.PreviewModUpdates.Value);
                    foreach (ModUpdate row in await required.Find())
                    {
                        LogFile.Write($"{row.Id} is required by {string.Join(", ", row.RequiredBy!)} and "
                            + (row.Added ? "not installed" : $"{row.Installed} is installed{(row.Enable ? " and disabled" : "")}") + ": "
                            + (row.Unavailable ?? (row.Latest.Length == 0 ? "it can be enabled" : $"{row.Latest} is available at {row.ReleaseUrl}")));
                        // The version that the mods requiring it accept is offered, not the update found above.
                        updates.RemoveAll(update => update.Id == row.Id);
                        updates.Add(row);
                    }
                }
                if (updates.Count > 0 && launch && Updater.LaunchGivenUp)
                {
                    LogFile.Write("the boot stopped waiting for the mod update check, so its updates are not offered this launch");
                }
                else if (updates.Count > 0)
                {
                    Volatile.Write(ref _pending, updates);
                }
            }
            catch (Exception e)
            {
                LogFile.Warn("mod update check failed: " + e.Message);
            }
        });
    }

    /// <summary>
    /// Returns, in manifest order, every enabled mod whose mod.toml has a version and either opts in to the mod index or
    /// has an update address, which the opt-in overrides. The mod with id core is the game's own content and is never
    /// checked.
    /// </summary>
    internal static List<UpdatableMod> Find(IEnumerable<(string Id, bool Enabled)> manifest, IReadOnlyDictionary<string, string> folders)
    {
        List<UpdatableMod> mods = [];
        foreach ((string id, bool enabled) in manifest)
        {
            if (!enabled || string.Equals(id, "core", StringComparison.OrdinalIgnoreCase) || !folders.TryGetValue(id, out string? folder))
            {
                continue;
            }
            if (Updatable(id, folders, message => LogFile.Warn($"{id}: {message}")) is UpdatableMod mod)
            {
                mods.Add(mod);
            }
        }
        return mods;
    }

    // The installed mod id as its mod.toml has it checked for updates, or null when it names neither the index nor an
    // address, or has no version.
    private static UpdatableMod? Updatable(string id, IReadOnlyDictionary<string, string> folders, Action<string>? log)
    {
        if (!folders.TryGetValue(id, out string? folder) || !File.Exists(Path.Combine(folder, "mod.toml")))
        {
            return null;
        }
        (string? version, string? address, _, bool index) = ReadToml(File.ReadAllText(Path.Combine(folder, "mod.toml")), log);
        return version is not null && (index || address is not null) ? new UpdatableMod(id, version, index ? null : address, index ? address : null) : null;
    }

    // Returns whether every enabled mod that requires a mod id accepts a version of it. Everything is accepted when the
    // game's mods cannot be read, as the download is checked against them again.
    private static Func<string, string, bool> Fits(IEnumerable<(string Id, bool Enabled)> manifest)
    {
        try
        {
            ModFacts[] enabled = [.. GameMods.Enabled(_installed.Scan, manifest).Values];
            return (id, version) => enabled.All(mod => mod.Requires.All(required =>
                required.Id != id || (GameMods.ParseVersion(version.Split('-')[0]) is object parsed && required.Accepts(parsed))));
        }
        catch (Exception e)
        {
            LogFile.Warn("the mods that enabled mods require could not be read, so updates are not checked against them: " + e.Message);
            return (_, _) => true;
        }
    }

    /// <summary>
    /// Reads from a mod.toml the top-level <c>version</c>, the <c>url</c> of the <c>[torpediaml.github]</c> table, and
    /// the <c>required_version</c> of the <c>[torpediaml]</c> table and whether that table has <c>index = true</c>.
    /// When <c>[torpediaml]</c> has <c>mod_version_preview = N</c>, the version reads as its release tag,
    /// <c>version</c>-preview.N, as the game accepts only MAJOR.MINOR.PATCH as a version. Only one-line strings without
    /// escapes, a whole number for <c>mod_version_preview</c> and a boolean for <c>index</c> are read, which is all
    /// these keys need; anything else reads as absent, except that a whole number for <c>required_version</c> is
    /// returned so that it is refused as not a version. An <c>update</c> or <c>preview</c> key in <c>[torpediaml]</c>
    /// is not read and is reported to <paramref name="log"/>.
    /// </summary>
    internal static (string? Version, string? Address, string? Required, bool Index) ReadToml(string text, Action<string>? log = null)
    {
        string table = "";
        string? version = null;
        string? address = null;
        string? required = null;
        string? preview = null;
        bool index = false;
        foreach (string line in text.ReplaceLineEndings("\n").Split('\n'))
        {
            if (line.TrimStart().StartsWith('['))
            {
                Match header = TablePattern().Match(line);
                table = header.Success ? header.Groups[1].Value : "[";
                continue;
            }
            Match match = KeyPattern().Match(line);
            if (!match.Success)
            {
                continue;
            }
            if (match.Groups[5].Success)
            {
                index |= table == "torpediaml" && match.Groups[1].Value == "index" && match.Groups[5].Value == "true";
                continue;
            }
            bool number = match.Groups[4].Success;
            string value = match.Groups[2].Success ? match.Groups[2].Value : match.Groups[number ? 4 : 3].Value;
            switch (table, match.Groups[1].Value, number)
            {
                case ("", "version", false):
                    version ??= value;
                    break;
                case ("torpediaml.github", "url", false):
                    address ??= value;
                    break;
                case ("torpediaml", "mod_version_preview", true):
                    preview ??= value;
                    break;
                case ("torpediaml", "required_version", _):
                    required ??= value;
                    break;
                case ("torpediaml", "update", _):
                    log?.Invoke("update in [torpediaml] is no longer read; name the address as url in [torpediaml.github]");
                    break;
                case ("torpediaml", "preview", _):
                    log?.Invoke("preview in [torpediaml] is no longer read; use mod_version_preview");
                    break;
            }
        }
        return (version is not null && preview is not null ? $"{version}-preview.{preview}" : version, address, required, index);
    }

    /// <summary>
    /// Asks the source that accepts each mod's address for its latest release, or <paramref name="indexEntry"/> for the
    /// index entry of a mod with no address, all mods at once, and returns the mods whose latest version
    /// <see cref="Updater.Offers"/> offers, previews included when <paramref name="preview"/> is true. A mod no source
    /// accepts is never requested. A mod whose check fails is reported to <paramref name="log"/> and left out;
    /// this never throws for one mod. A version of a mod id that <paramref name="fits"/>, when given, does not accept is
    /// not offered, so that an update does not stop a mod that requires it from loading.
    /// </summary>
    internal static async Task<List<ModUpdate>> Check(
        IEnumerable<UpdatableMod> mods, IReadOnlyList<IModUpdateSource> sources, Func<string, Task<string?>> indexEntry, Action<string> log, bool preview,
        Func<string, string, bool>? fits = null)
    {
        ModUpdate?[] results = await Task.WhenAll(mods.Select(mod => CheckOne(mod, sources, indexEntry, log, preview, fits)));
        return [.. results.OfType<ModUpdate>()];
    }

    /// <summary>
    /// Pushes the popup for updates found by the check, once. Called on the game's main thread before it draws popups.
    /// </summary>
    public static void OpenPending()
    {
        if (Volatile.Read(ref _pending) is null || Interlocked.Exchange(ref _pending, null) is not List<ModUpdate> updates)
        {
            return;
        }
        try
        {
            OpenPopup(updates);
            LogFile.Write("mod update popup opened");
        }
        catch (Exception e)
        {
            LogFile.Warn("the mod update popup could not be opened: " + e);
        }
    }

    private static async Task<ModUpdate?> CheckOne(
        UpdatableMod mod, IReadOnlyList<IModUpdateSource> sources, Func<string, Task<string?>> indexEntry, Action<string> log, bool preview,
        Func<string, string, bool>? fits)
    {
        IModUpdateSource? source = mod.Address is null ? null : sources.FirstOrDefault(source => source.Accepts(mod.Address));
        if (mod.Address is not null && source is null)
        {
            log($"{mod.Id}: update address {mod.Address} is not https://github.com/<owner>/<repo>, so it is not checked");
            return null;
        }
        if (Updater.ParseTag(mod.Version, preview: true) is not ReleaseVersion installed)
        {
            log($"{mod.Id}: version {mod.Version} is not MAJOR.MINOR.PATCH, so it is not checked");
            return null;
        }
        try
        {
            if (mod.Address is null || source is null)
            {
                if (await indexEntry(mod.Id) is string entry)
                {
                    return ModIndex.Read(entry, mod, installed, preview, fits is null ? null : version => fits(mod.Id, version));
                }
                log($"{mod.Id}: it is not listed in the mod index");
                return null;
            }
            string? tag = await source.LatestTag(mod.Address, preview);
            if (tag is null)
            {
                log($"{mod.Id}: no release found at {mod.Address}");
                return null;
            }
            if (Updater.ParseTag(tag, preview) is null)
            {
                log($"{mod.Id}: latest release tag {tag} is not MAJOR.MINOR.PATCH, so it is ignored");
                return null;
            }
            if (!Updater.Offers(tag, installed, preview, skipped: null))
            {
                return null;
            }
            if (fits?.Invoke(mod.Id, tag) == false)
            {
                log($"{mod.Id}: {tag} is released, but an enabled mod requires another version, so it is not offered");
                return null;
            }
            return new ModUpdate(mod.Id, mod.Version, tag, source.ReleaseUrl(mod.Address, tag), source.DownloadUrl(mod.Address, mod.Id, tag), mod.Address);
        }
        catch (Exception e)
        {
            log($"{mod.Id}: update check failed: {e.Message}");
            return null;
        }
    }

    // Separate so that a game whose popup types have changed fails here, inside the caller's try, and not when the caller
    // is compiled.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void OpenPopup(List<ModUpdate> updates) =>
        ModUpdatePopup.Open(updates, _installed.Scan, _installed.Manifest, _installed.Folders);

    [GeneratedRegex("""^\s*\[\s*([A-Za-z0-9_-]+(?:\.[A-Za-z0-9_-]+)*)\s*\]\s*(?:#.*)?$""")]
    private static partial Regex TablePattern();

    [GeneratedRegex("""^\s*(version|url|mod_version_preview|required_version|index|update|preview)\s*=\s*(?:"([^"\\]*)"|'([^']*)'|([0-9]+)|(true|false))\s*(?:#.*)?$""")]
    private static partial Regex KeyPattern();
}
