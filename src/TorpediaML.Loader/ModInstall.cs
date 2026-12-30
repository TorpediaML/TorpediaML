using System.IO.Compression;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Security.Cryptography;
using HarmonyLib;

namespace TorpediaML;

/// <summary>
/// What the update checks need to know of a mod, read from the game's own parsed mod so that version ranges are judged
/// as the game judges them. <see cref="ParsedVersion"/> is the game's version value, passed back to
/// <see cref="ModRequirement.Accepts"/>.
/// </summary>
internal sealed record ModFacts(
    string Id,
    string Version,
    object ParsedVersion,
    bool FitsGame,
    string GameVersions,
    IReadOnlyList<ModRequirement> Requires,
    IReadOnlyList<ModRequirement> Incompatible);

/// <summary>
/// One entry of a mod's requires or incompatible list. <see cref="Text"/> is the entry as the game prints it.
/// </summary>
internal sealed record ModRequirement(string Id, string Text, Func<object, bool> Accepts);

/// <summary>
/// Downloads a mod's release into a staging folder, checks it, and swaps staged mods into the Mods folder when the game
/// next starts. A loaded mod's files are locked while the game runs, so nothing is replaced before then.
/// </summary>
internal static class ModInstall
{
    private const long _maxDownloadBytes = 512L * 1024 * 1024;

    private const long _maxExtractedBytes = 2L * 1024 * 1024 * 1024;

    private const int _maxEntries = 20000;

    /// <summary>
    /// The folder that holds each staged mod as &lt;mod id&gt; and, once it is ready, &lt;mod id&gt;.ready naming the
    /// folder it replaces.
    /// </summary>
    public static string UpdatesRoot => Path.Combine(SettingsManager.Root, "Updates");

    /// <summary>
    /// True when a download may be fetched from <paramref name="location"/>, where github.com redirects a release file.
    /// </summary>
    internal static bool IsDownloadHost(Uri location) =>
        location.IsAbsoluteUri
        && location.Scheme == Uri.UriSchemeHttps
        && location.Host.EndsWith(".githubusercontent.com", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Downloads <paramref name="url"/> to <paramref name="file"/>, reporting progress as a percentage when the size is
    /// known. One redirect is followed, and only to a GitHub download host.
    /// </summary>
    public static async Task Download(string url, string file, Action<int> progress, CancellationToken cancel)
    {
#if DEBUG
        if (TestHooks.DownloadFolder is string folder)
        {
            File.Copy(Path.Combine(folder, Path.GetFileName(new Uri(url).AbsolutePath)), file, overwrite: true);
            return;
        }
#endif
        using HttpClient http = Updater.CreateClient(redirects: false, TimeSpan.FromSeconds(30));
        HttpResponseMessage response = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cancel);
        try
        {
            if ((int)response.StatusCode is >= 301 and <= 308 && response.Headers.Location is Uri location)
            {
                if (!IsDownloadHost(location))
                {
                    throw new InvalidDataException("The download was redirected away from GitHub.");
                }
                response.Dispose();
                response = await http.GetAsync(location, HttpCompletionOption.ResponseHeadersRead, cancel);
            }
            if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
            {
                throw new InvalidDataException($"The release has no file named {Path.GetFileName(new Uri(url).AbsolutePath)}.");
            }
            response.EnsureSuccessStatusCode();
            long length = response.Content.Headers.ContentLength ?? 0;
            if (length > _maxDownloadBytes)
            {
                throw new InvalidDataException("The download is too large.");
            }
            await using Stream source = await response.Content.ReadAsStreamAsync(cancel);
            await using FileStream target = File.Create(file);
            byte[] buffer = new byte[81920];
            long done = 0;
            int read;
            while ((read = await source.ReadAsync(buffer, cancel)) > 0)
            {
                done += read;
                if (done > _maxDownloadBytes)
                {
                    throw new InvalidDataException("The download is too large.");
                }
                await target.WriteAsync(buffer.AsMemory(0, read), cancel);
                if (length > 0)
                {
                    progress((int)(done * 100 / length));
                }
            }
        }
        finally
        {
            response.Dispose();
        }
    }

    /// <summary>
    /// Checks that <paramref name="file"/> is the file the mod index lists.
    /// </summary>
    /// <exception cref="InvalidDataException">Its size or SHA-256 differs.</exception>
    internal static void Verify(string file, ListedFile listed)
    {
        using FileStream stream = File.OpenRead(file);
        if (stream.Length != listed.Size
            || !Convert.ToHexString(SHA256.HashData(stream)).Equals(listed.Sha256, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException("The download is not the file listed in the mod index.");
        }
    }

    /// <summary>
    /// Extracts a mod's release zip into <paramref name="stage"/>, which ends up with mod.toml at its top level. The zip
    /// holds the mod's files either at its top level or in one folder at its top level, which is left out.
    /// </summary>
    /// <exception cref="InvalidDataException">An entry points outside <paramref name="stage"/>, the zip holds too many
    /// files or bytes, or it has mod.toml neither at its top level nor in one folder that holds everything.</exception>
    internal static void Extract(string zipFile, string stage, long maxBytes = _maxExtractedBytes, int maxEntries = _maxEntries)
    {
        string root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(stage)) + Path.DirectorySeparatorChar;
        using ZipArchive archive = ZipFile.OpenRead(zipFile);
        if (archive.Entries.Count > maxEntries)
        {
            throw new InvalidDataException("The download holds too many files.");
        }
        // Zips written by Windows PowerShell separate folders with a backslash.
        string[] names = [.. archive.Entries.Select(entry => entry.FullName.Replace('\\', '/'))];
        string folder = ModFolder(names);
        long written = 0;
        byte[] buffer = new byte[81920];
        for (int i = 0; i < names.Length; i++)
        {
            ZipArchiveEntry entry = archive.Entries[i];
            if (names[i].EndsWith('/'))
            {
                continue;
            }
            string target = Path.GetFullPath(Path.Combine(root, names[i][folder.Length..]));
            if (!target.StartsWith(root, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException($"{entry.FullName} in the download points outside the mod folder.");
            }
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            using Stream source = entry.Open();
            using FileStream file = File.Create(target);
            int read;
            // Counted as it is written, as the size a zip declares for an entry is not to be trusted.
            while ((read = source.Read(buffer)) > 0)
            {
                written += read;
                if (written > maxBytes)
                {
                    throw new InvalidDataException("The download unpacks to more than is allowed.");
                }
                file.Write(buffer, 0, read);
            }
        }
    }

    /// <summary>
    /// Returns "" when <paramref name="names"/> has mod.toml at the top, or "&lt;folder&gt;/" when every entry is in that
    /// one folder and mod.toml is directly in it.
    /// </summary>
    private static string ModFolder(string[] names)
    {
        if (names.Contains("mod.toml", StringComparer.OrdinalIgnoreCase))
        {
            return "";
        }
        string folder = names.Length > 0 ? names[0].Split('/')[0] + "/" : "";
        if (folder.Length > 1
            && names.Contains(folder + "mod.toml", StringComparer.OrdinalIgnoreCase)
            && names.All(name => name.StartsWith(folder, StringComparison.OrdinalIgnoreCase)))
        {
            return folder;
        }
        throw new InvalidDataException("The download has no mod.toml at its top level or in a single folder that holds all its files.");
    }

    /// <summary>
    /// Returns why <paramref name="update"/> must not replace the installed mod <paramref name="id"/>, or null when it
    /// may. <paramref name="enabled"/> holds every enabled mod by id as it will be once the updates staged so far are
    /// applied. <paramref name="notChecked"/> holds the mods with an update the player did not check, which a refusal for
    /// a required mod's version asks the player to check too. With <paramref name="newInstall"/>, <paramref name="update"/>
    /// is a mod that is not installed yet, and a mod it requires that is missing is not a reason: it is offered once
    /// this one is installed.
    /// </summary>
    internal static string? Refusal(
        ModFacts update, string id, string tag, IReadOnlyDictionary<string, ModFacts> enabled, string gameVersion, IReadOnlySet<string> notChecked,
        bool newInstall = false)
    {
        if (update.Id != id)
        {
            return $"The download is the mod {update.Id}, not {id}.";
        }
        if (update.Version != tag)
        {
            return $"The download is version {update.Version}, not {tag}.";
        }
        if (!update.FitsGame)
        {
            return $"It needs game version {update.GameVersions}; this is {gameVersion}.";
        }
        foreach (ModRequirement required in update.Requires)
        {
            if (!enabled.TryGetValue(required.Id, out ModFacts? other))
            {
                if (newInstall)
                {
                    continue;
                }
                return $"It requires {required.Text}, which is not installed and enabled.";
            }
            if (!required.Accepts(other.ParsedVersion))
            {
                return $"It requires {required.Text}; {other.Version} is installed."
                    + (notChecked.Contains(required.Id) ? $" Check the update of {required.Id} too." : "");
            }
        }
        foreach (ModRequirement clash in update.Incompatible)
        {
            if (enabled.TryGetValue(clash.Id, out ModFacts? other) && clash.Accepts(other.ParsedVersion))
            {
                return $"It is incompatible with {clash.Id}, which is enabled.";
            }
        }
        foreach (ModFacts other in enabled.Values.Where(other => other.Id != id))
        {
            foreach (ModRequirement required in other.Requires)
            {
                if (required.Id == id && !required.Accepts(update.ParsedVersion))
                {
                    return $"{other.Id} requires {required.Text}.";
                }
            }
            foreach (ModRequirement clash in other.Incompatible)
            {
                if (clash.Id == id && clash.Accepts(update.ParsedVersion))
                {
                    return $"{other.Id} is enabled and incompatible with this version.";
                }
            }
        }
        return null;
    }

    /// <summary>
    /// Returns what the player must accept before the update is used, or null when there is nothing to accept. An address
    /// is null for a version that takes its updates from the mod index; <paramref name="leavesIndex"/> is true when the
    /// installed version does and the update does not. <paramref name="named"/> is the address the installed version
    /// names when the mod index lists the update, at <paramref name="release"/>, in another repository.
    /// </summary>
    internal static string? Warning(
        string id, bool hadCode, bool hasCode, string? address, string? newAddress, bool leavesIndex, string? named = null, string? release = null)
    {
        List<string> warnings = [];
        if (named is not null)
        {
            warnings.Add($"is listed in the mod index from {release}, not from {named}, which the installed version names");
        }
        if (hasCode && !hadCode)
        {
            warnings.Add("adds code that runs on your computer, which the installed version does not have");
        }
        if (leavesIndex)
        {
            warnings.Add("leaves the mod index, so its future updates are not checked against it");
        }
        else if (newAddress is not null && newAddress != address)
        {
            warnings.Add($"takes its future updates from {newAddress} and no longer from {address}");
        }
        return warnings.Count == 0 ? null : $"The update of {id} {string.Join(", and ", warnings)}.";
    }

    /// <summary>
    /// Returns <paramref name="ids"/> with every mod after the mods among them that it requires, as
    /// <paramref name="requires"/> names them.
    /// </summary>
    internal static List<string> Ordered(IReadOnlyList<string> ids, Func<string, IEnumerable<string>> requires)
    {
        List<string> ordered = [];
        HashSet<string> visited = [];
        foreach (string id in ids)
        {
            Visit(id);
        }
        return ordered;

        void Visit(string id)
        {
            if (!ids.Contains(id) || !visited.Add(id))
            {
                return;
            }
            foreach (string required in requires(id))
            {
                Visit(required);
            }
            ordered.Add(id);
        }
    }

    /// <summary>
    /// Returns what closing the update popup does to the manifest. <paramref name="rows"/> holds each mod it listed
    /// and whether that mod is ready. Disabled is every enabled mod with a mod in its chain of required mods that is
    /// not ready. Enabled is every ready mod that is installed and disabled, and that a mod still enabled requires.
    /// </summary>
    internal static (HashSet<string> Disable, List<string> Enable) Closing(IReadOnlyCollection<(ModUpdate Update, bool Ready)> rows)
    {
        HashSet<string> disable = [.. rows.Where(row => !row.Ready).SelectMany(row => row.Update.Roots ?? [])];
        return (disable, [.. rows
            .Where(row => row.Ready && row.Update.Enable && row.Update.Roots?.Any(root => !disable.Contains(root)) == true)
            .Select(row => row.Update.Id)]);
    }

    /// <summary>
    /// Returns the enabled mods of <paramref name="mods"/> that cannot load: a mod they require is not enabled, or
    /// cannot load itself. <paramref name="enabled"/> holds the id of every enabled mod, the game's own content included.
    /// </summary>
    internal static HashSet<string> Unmet(IReadOnlyCollection<ModFacts> mods, IEnumerable<string> enabled)
    {
        HashSet<string> usable = [.. enabled];
        HashSet<string> unmet = [];
        while (mods.Where(mod => usable.Contains(mod.Id) && mod.Requires.Any(required => !usable.Contains(required.Id))).ToList() is { Count: > 0 } dropped)
        {
            foreach (ModFacts mod in dropped)
            {
                usable.Remove(mod.Id);
                unmet.Add(mod.Id);
            }
        }
        return unmet;
    }

    /// <summary>
    /// Returns <paramref name="ids"/>, the manifest's order, with each of <paramref name="added"/> moved to just before
    /// the first mod that requires it, as the game refuses a mod listed before a mod it requires. Mods that require
    /// each other keep some order; the game refuses those either way.
    /// </summary>
    internal static List<string> Placed(IReadOnlyList<string> ids, IReadOnlyCollection<string> added, Func<string, IEnumerable<string>> requires)
    {
        List<string> placed = [.. ids];
        // A move can put a mod before one it requires itself, so the moves repeat until none is needed.
        for (int pass = 0; pass <= added.Count; pass++)
        {
            bool moved = false;
            foreach (string id in added)
            {
                int from = placed.IndexOf(id);
                int to = placed.FindIndex(other => requires(other).Contains(id));
                if (from >= 0 && to >= 0 && to < from)
                {
                    placed.RemoveAt(from);
                    placed.Insert(to, id);
                    moved = true;
                }
            }
            if (!moved)
            {
                break;
            }
        }
        return placed;
    }

    /// <summary>
    /// Returns the version of the assembly <paramref name="name"/> that <paramref name="dll"/> references, read from its
    /// metadata without loading it, or null when <paramref name="dll"/> is not a managed assembly or has no such reference.
    /// </summary>
    internal static Version? ReferencedVersion(string dll, string name = "Torpedia")
    {
        try
        {
            using PEReader pe = new(File.OpenRead(dll));
            if (!pe.HasMetadata)
            {
                return null;
            }
            MetadataReader metadata = pe.GetMetadataReader();
            foreach (AssemblyReferenceHandle handle in metadata.AssemblyReferences)
            {
                AssemblyReference reference = metadata.GetAssemblyReference(handle);
                if (metadata.StringComparer.Equals(reference.Name, name))
                {
                    return reference.Version;
                }
            }
            return null;
        }
        catch (BadImageFormatException)
        {
            return null;
        }
    }

    /// <summary>
    /// Returns why code built against assembly version <paramref name="builtFor"/> of <paramref name="what"/>, the game
    /// or TorpediaML, cannot run on <paramref name="running"/>, or null when it can. A reference to a higher assembly
    /// version than the one loaded does not bind.
    /// </summary>
    internal static string? CodeRefusal(Version? builtFor, Version running, string what = "game") =>
        builtFor is not null && builtFor > running
            ? $"Its code was built for {what} version {builtFor.ToString(3)}; this is {running.ToString(3)}."
            : null;

    /// <summary>
    /// Returns why a mod whose mod.toml names <paramref name="required"/> as its <c>required_version</c> cannot run on
    /// TorpediaML <paramref name="current"/>, or null when it can or names none. A value that is not a release or
    /// preview tag is refused, so a typo never lets the mod through.
    /// </summary>
    internal static string? LoaderRefusal(string? required, ReleaseVersion current) =>
        required is null ? null
        : Updater.ParseTag(required, preview: true) is not ReleaseVersion needed
            ? $"Its required_version {required} is not a TorpediaML version such as 0.6.0 or 0.6.0-preview.1."
        : needed > current ? $"It needs TorpediaML {needed}; you have {current}. Update TorpediaML first."
        : null;

    /// <summary>
    /// Returns why the code of the installed <paramref name="mod"/> cannot run on TorpediaML <paramref name="current"/>,
    /// whose assembly version is <paramref name="loader"/>, or null when it can: by the <c>required_version</c> in its
    /// mod.toml, then by the TorpediaML its DLLs were built against. A file that cannot be read is not a reason.
    /// </summary>
    internal static string? LoadRefusal(CodeMod mod, ReleaseVersion current, Version loader)
    {
        try
        {
            string toml = Path.Combine(mod.Directory, "mod.toml");
            return (File.Exists(toml) ? LoaderRefusal(ModUpdates.ReadToml(File.ReadAllText(toml)).Required, current) : null)
                ?? mod.Dlls
                    .Select(dll => CodeRefusal(ReferencedVersion(dll, "TorpediaML.Loader"), loader, "TorpediaML"))
                    .FirstOrDefault(reason => reason is not null);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    public static bool HasCode(string folder) =>
        Directory.Exists(Path.Combine(folder, "Code")) && Directory.EnumerateFiles(Path.Combine(folder, "Code"), "*.dll").Any();

    /// <summary>
    /// Marks the mod staged in <paramref name="updatesRoot"/> as ready to replace <paramref name="target"/> at the next start.
    /// </summary>
    public static void MarkReady(string updatesRoot, string id, string target) =>
        File.WriteAllText(Path.Combine(updatesRoot, id + ".ready"), target);

    /// <summary>
    /// Deletes what is staged for <paramref name="id"/>. A failure is ignored, as <see cref="Apply"/> clears leftovers.
    /// </summary>
    public static void Unstage(string updatesRoot, string id)
    {
        try
        {
            File.Delete(Path.Combine(updatesRoot, id + ".ready"));
            File.Delete(Path.Combine(updatesRoot, id + ".zip"));
            string stage = Path.Combine(updatesRoot, id);
            if (Directory.Exists(stage))
            {
                Directory.Delete(stage, recursive: true);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
        }
    }

    /// <summary>
    /// Swaps every ready mod in <paramref name="updatesRoot"/> into the folder it replaces, which must be a folder
    /// directly inside <paramref name="modsFolder"/>, then deletes everything else staged. A ready mod whose folder,
    /// named as its id, does not exist is a mod that was not installed: it is moved in, and its id is returned. A mod
    /// whose swap fails keeps its installed version. When the installed version cannot be moved back either, the staging
    /// folder is kept, as it then holds that version. Never throws.
    /// </summary>
    public static List<string> Apply(string updatesRoot, string modsFolder, Action<string> log, Action<string> warn)
    {
        List<string> added = [];
        if (!Directory.Exists(updatesRoot))
        {
            return added;
        }
        bool keep = false;
        try
        {
            string mods = Path.TrimEndingDirectorySeparator(Path.GetFullPath(modsFolder));
            foreach (string marker in Directory.GetFiles(updatesRoot, "*.ready"))
            {
                string id = Path.GetFileNameWithoutExtension(marker);
                // Kept outside the Mods folder, where the game would read it as a second mod with the same id.
                string old = Path.Combine(updatesRoot, id + ".old");
                string target = "";
                try
                {
                    target = Path.TrimEndingDirectorySeparator(Path.GetFullPath(File.ReadAllText(marker)));
                    if (ApplyOne(Path.Combine(updatesRoot, id), old, target, mods, id))
                    {
                        added.Add(id);
                        log($"{id} is installed");
                    }
                    else
                    {
                        log($"{id} is updated");
                    }
                }
                catch (Exception e) when (target.Length > 0 && Directory.Exists(old) && !Directory.Exists(target))
                {
                    keep = true;
                    warn($"{id} was not updated and its installed version could not be put back. Move {old} to {target}: {e.Message}");
                }
                catch (Exception e)
                {
                    warn($"{id} was not updated and stays as installed: {e.Message}");
                }
            }
            if (!keep)
            {
                Directory.Delete(updatesRoot, recursive: true);
            }
        }
        catch (Exception e)
        {
            warn("staged mod updates could not be cleared: " + e.Message);
        }
        return added;
    }

    // Returns true when the mod was not installed before.
    private static bool ApplyOne(string stage, string old, string target, string mods, string id)
    {
        bool added = !Directory.Exists(target) && string.Equals(Path.GetFileName(target), id, StringComparison.Ordinal);
        if (!string.Equals(Path.GetDirectoryName(target), mods, StringComparison.OrdinalIgnoreCase) || !(added || Directory.Exists(target)))
        {
            throw new InvalidDataException($"{target} is not a mod folder in {mods}.");
        }
        if (!File.Exists(Path.Combine(stage, "mod.toml")))
        {
            throw new InvalidDataException("nothing is staged for it.");
        }
        if (added)
        {
            Directory.Move(stage, target);
            return true;
        }
        if (Directory.Exists(old))
        {
            Directory.Delete(old, recursive: true);
        }
        Directory.Move(target, old);
        try
        {
            Directory.Move(stage, target);
        }
        catch
        {
            Directory.Move(old, target);
            throw;
        }
        return false;
    }
}

/// <summary>
/// Reads the game's own parsed mods by name, as its mod types are not referenced at compile time.
/// </summary>
internal static class GameMods
{
    /// <summary>
    /// The Mods folder and the manifest file the game read its mod list from.
    /// </summary>
    public static (string ModsRoot, string ManifestPath) ManifestFile { get; set; }

    /// <summary>
    /// The running game's version as the game prints it.
    /// </summary>
    public static string GameVersion => (string)Traverse.Create(Current()).Method("ToNumericString").GetValue();

    /// <summary>
    /// Every enabled mod of <paramref name="scan"/>, the game's scan of the Mods folder, by id.
    /// </summary>
    public static Dictionary<string, ModFacts> Enabled(object scan, IEnumerable<(string Id, bool Enabled)> manifest)
    {
        HashSet<string> enabled = [.. manifest.Where(entry => entry.Enabled).Select(entry => entry.Id)];
        return All(scan).Where(mod => enabled.Contains(mod.Key)).ToDictionary(StringComparer.Ordinal);
    }

    /// <summary>
    /// Every mod of <paramref name="scan"/>, the game's scan of the Mods folder, by id.
    /// </summary>
    public static Dictionary<string, ModFacts> All(object scan)
    {
        Dictionary<string, ModFacts> facts = new(StringComparer.Ordinal);
        foreach (object mod in (System.Collections.IEnumerable)Traverse.Create(scan).Field("Valid").GetValue())
        {
            ModFacts one = Facts(mod);
            facts[one.Id] = one;
        }
        return facts;
    }

    /// <summary>
    /// The game's version value of <paramref name="version"/>, MAJOR.MINOR.PATCH, for <see cref="ModRequirement.Accepts"/>,
    /// or null when the game does not read it as a version.
    /// </summary>
    public static object? ParseVersion(string version)
    {
        try
        {
            return AccessTools.Method(AccessTools.TypeByName("Torpedia.VersionInfo"), "Parse", [typeof(string)]).Invoke(null, [version]);
        }
        catch (TargetInvocationException)
        {
            return null;
        }
    }

    /// <summary>
    /// Sets the mods <paramref name="ids"/> to disabled in the manifest file, read anew so that what the player changed
    /// in the game's mod list since the start is kept.
    /// </summary>
    public static void Disable(IReadOnlySet<string> ids)
    {
        object manifest = ReadManifest();
        foreach (object entry in (System.Collections.IEnumerable)Traverse.Create(manifest).Property("Mods").GetValue())
        {
            Traverse traverse = Traverse.Create(entry);
            if (ids.Contains(traverse.Property<string>("Id").Value))
            {
                traverse.Field<bool>("Enabled").Value = false;
            }
        }
        Write(ManifestFile.ManifestPath, manifest);
    }

    /// <summary>
    /// Sets the installed mods <paramref name="ids"/> to enabled in the manifest file, read anew, and moves each before
    /// the first mod that requires it.
    /// </summary>
    public static void Enable(IReadOnlyCollection<string> ids, object scan) => Place(ReadManifest(), ManifestFile.ManifestPath, ids, scan);

    /// <summary>
    /// Enables the mods <paramref name="added"/> in <paramref name="manifest"/>, the game's manifest, moves each before
    /// the first mod that requires it, and writes the manifest file.
    /// </summary>
    public static void Place(object manifest, string manifestPath, IReadOnlyCollection<string> added, object scan)
    {
        Dictionary<string, ModFacts> facts = All(scan);
        System.Collections.IList mods = (System.Collections.IList)Traverse.Create(manifest).Property("Mods").GetValue();
        Dictionary<string, object> entries = [];
        List<string> ids = [];
        foreach (object entry in mods)
        {
            Traverse traverse = Traverse.Create(entry);
            string id = traverse.Property<string>("Id").Value;
            entries[id] = entry;
            ids.Add(id);
            if (added.Contains(id))
            {
                traverse.Field<bool>("Enabled").Value = true;
            }
        }
        List<string> placed = ModInstall.Placed(
            ids, added, id => facts.TryGetValue(id, out ModFacts? mod) ? mod.Requires.Select(required => required.Id) : []);
        mods.Clear();
        foreach (string id in placed)
        {
            mods.Add(entries[id]);
        }
        Write(manifestPath, manifest);
    }

    private static object ReadManifest() =>
        AccessTools.Method("Torpedia.ModSystem.ContentLibrary:ReadOrCreateModManifest").Invoke(null, [ManifestFile.ModsRoot, ManifestFile.ManifestPath])
        ?? throw new InvalidOperationException("The game returned no manifest.");

    private static void Write(string manifestPath, object manifest) =>
        AccessTools.Method("Torpedia.ModSystem.ContentLibrary:WriteModManifestFile").Invoke(null, [manifestPath, manifest]);

    /// <summary>
    /// Has the game read the mod staged in <paramref name="stage"/>, a folder directly inside
    /// <paramref name="updatesRoot"/>, and returns it.
    /// </summary>
    /// <exception cref="InvalidDataException">The game does not accept the folder as a mod.</exception>
    public static ModFacts Staged(string updatesRoot, string stage)
    {
        object scan = AccessTools.Method("Torpedia.ModSystem.ContentLibrary:ScanUserMods").Invoke(null, [updatesRoot])
            ?? throw new InvalidOperationException("The game returned no scan.");
        string folder = Path.GetFileName(stage);
        foreach (object mod in (System.Collections.IEnumerable)Traverse.Create(scan).Field("Valid").GetValue())
        {
            if (string.Equals(Path.GetFileName(Traverse.Create(mod).Field<string>("DirectoryPath").Value), folder, StringComparison.OrdinalIgnoreCase))
            {
                return Facts(mod);
            }
        }
        foreach (object invalid in (System.Collections.IEnumerable)Traverse.Create(scan).Field("Invalid").GetValue())
        {
            Traverse traverse = Traverse.Create(invalid);
            if (string.Equals(traverse.Property<string>("Folder").Value, folder, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException("The download is not a valid mod: " + traverse.Property<string>("Reason").Value);
            }
        }
        throw new InvalidDataException("The download is not a valid mod.");
    }

    private static object Current() =>
        AccessTools.Field(AccessTools.TypeByName("Torpedia.VersionInfo"), "Current")?.GetValue(null)
        ?? throw new MissingFieldException("Torpedia.VersionInfo.Current was not found.");

    private static ModFacts Facts(object mod)
    {
        Traverse traverse = Traverse.Create(mod);
        object game = Current();
        object gameVersions = traverse.Field("GameVersions").GetValue();
        bool fits = Traverse.Create(game).Property<bool>("IsUnstamped").Value
            || Traverse.Create(gameVersions).Property<bool>("IsAny").Value
            || Contains(gameVersions, game);
        return new ModFacts(
            traverse.Field<string>("Id").Value,
            traverse.Field<string>("Version").Value,
            traverse.Field("ParsedVersion").GetValue(),
            fits,
            gameVersions.ToString() ?? "",
            Requirements(traverse.Field("RequiredMods").GetValue()),
            Requirements(traverse.Field("IncompatibleMods").GetValue()));
    }

    private static List<ModRequirement> Requirements(object relations)
    {
        List<ModRequirement> requirements = [];
        foreach (object relation in (System.Collections.IEnumerable)relations)
        {
            Traverse traverse = Traverse.Create(relation);
            object range = traverse.Property("Range").GetValue();
            requirements.Add(new ModRequirement(traverse.Property<string>("Id").Value, relation.ToString() ?? "", version => Contains(range, version)));
        }
        return requirements;
    }

    // VersionRange.Contains takes its version by reference, which a reflection call fills from the boxed value.
    private static bool Contains(object range, object version)
    {
        MethodInfo contains = AccessTools.Method(range.GetType(), "Contains")
            ?? throw new MissingMethodException("VersionRange.Contains was not found.");
        return (bool)contains.Invoke(range, [version])!;
    }
}
