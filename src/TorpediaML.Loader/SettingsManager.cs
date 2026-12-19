using System.Reflection;
using System.Text.RegularExpressions;

namespace TorpediaML;

/// <summary>
/// Keeps TorpediaML's own settings and each code mod's in Config\TorpediaML beside the game's Mods folder:
/// TorpediaML.json, Mods\&lt;mod id&gt;.json, and each mod's data folder in Data\&lt;mod id&gt;.
/// </summary>
internal static partial class SettingsManager
{
    private static readonly List<ModSettings> _sections = [];

    public static string Root { get; private set; } = "";

    /// <summary>
    /// The game's Mods folder.
    /// </summary>
    public static string ModsFolder { get; private set; } = "";

    public static ModSetting<bool> CheckForUpdates { get; private set; } = null!;

    public static ModSetting<bool> CheckForModUpdates { get; private set; } = null!;

    /// <summary>
    /// The most seconds the boot waits for the update checks started at launch. Read at the wait.
    /// </summary>
    public static ModSetting<int> UpdateWait { get; private set; } = null!;

    public static ModSetting<bool> PreviewUpdates { get; private set; } = null!;

    public static ModSetting<bool> PreviewModUpdates { get; private set; } = null!;

    /// <summary>
    /// The TorpediaML version the player chose to skip, or empty.
    /// </summary>
    public static ModSetting<string> SkippedVersion { get; private set; } = null!;

    /// <summary>
    /// TorpediaML's section, then each mod's in load order.
    /// </summary>
    public static IReadOnlyList<ModSettings> Sections => _sections;

    /// <summary>
    /// Finds the game's Mods folder, reads TorpediaML's settings and applies the files older versions used. Runs before
    /// the assembly resolver is in place, so it uses no Harmony.
    /// </summary>
    public static void Start(Assembly game)
    {
        string mods = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Personal), "My Games", "Torpedia", "Mods");
        try
        {
            mods = game.GetType("Torpedia.Defines+Paths")?.GetField("Mods")?.GetValue(null) as string
                ?? throw new MissingFieldException("Torpedia.Defines+Paths.Mods was not found.");
        }
        catch (Exception e)
        {
            LogFile.Warn($"the game's Mods folder is unknown, {mods} is assumed: {e.Message}");
        }
        ModsFolder = mods;
        Start(RootFor(mods), Path.GetDirectoryName(typeof(SettingsManager).Assembly.Location)!);
    }

    /// <summary>
    /// Starts with the settings in <paramref name="root"/> and applies the no-update and skipped-version files found in
    /// <paramref name="legacyFolder"/>, deleting each.
    /// </summary>
    internal static void Start(string root, string legacyFolder)
    {
        Root = root;
        _sections.Clear();
        ModSettings own = new("TorpediaML", "TorpediaML", Path.Combine(root, "TorpediaML.json"));
        CheckForUpdates = own.Toggle("check-updates", "Check for TorpediaML updates", true);
        // Until the player sets it, it has the value of CheckForUpdates.
        CheckForModUpdates = own.Toggle("check-mod-updates", "Check for mod updates", CheckForUpdates.Value);
        PreviewUpdates = own.Toggle("preview-updates", "Use preview versions of TorpediaML", false);
        PreviewModUpdates = own.Toggle("preview-mod-updates", "Use preview versions of mods", false);
        UpdateWait = own.Slider("update-wait", "Seconds to wait for update checks at start", 3, 3, 20);
        SkippedVersion = own.Hidden("skipped-version", "");
        _sections.Add(own);
        Migrate(own, legacyFolder);
    }

    internal static string RootFor(string modsFolder)
    {
        string mods = Path.TrimEndingDirectorySeparator(Path.GetFullPath(modsFolder));
        // A Mods folder that is a drive root has no parent, so the settings go inside it.
        return Path.Combine(Path.GetDirectoryName(mods) ?? mods, "Config", "TorpediaML");
    }

    /// <summary>
    /// Creates the settings section of a mod, shown under Mod settings after those before it.
    /// </summary>
    /// <exception cref="ArgumentException"><paramref name="modId"/> breaks the game's rule for mod ids, or keeps it but
    /// cannot be used as a file name on Windows.</exception>
    public static ModSettings For(string modId, string name)
    {
        if (!ModIdPattern().IsMatch(modId))
        {
            throw new ArgumentException($"{modId} is not a valid mod id.", nameof(modId));
        }
        if (modId.EndsWith('.') || ReservedNamePattern().IsMatch(modId))
        {
            throw new ArgumentException($"{modId} cannot be used as a file name on Windows.", nameof(modId));
        }
        ModSettings settings = new(modId, name, Path.Combine(Root, "Mods", modId + ".json"));
        _sections.Add(settings);
        return settings;
    }

    public static string DataDirectory(string modId) => Path.Combine(Root, "Data", modId);

    /// <summary>
    /// True when a section holds an edit from the Settings tabs that is not applied yet.
    /// </summary>
    public static bool HasHeld => _sections.Exists(section => section.HasHeld);

    /// <summary>
    /// Applies the held edits of every section and writes each section that changed.
    /// </summary>
    public static void ApplyHeld()
    {
        foreach (ModSettings section in _sections)
        {
            section.ApplyHeld();
        }
    }

    /// <summary>
    /// Drops the held edits of every section, leaving the applied values.
    /// </summary>
    public static void DiscardHeld()
    {
        foreach (ModSettings section in _sections)
        {
            section.DiscardHeld();
        }
    }

    // An old file is deleted only once its setting is written, so a failed write is tried again at the next start.
    private static void Migrate(ModSettings own, string legacyFolder)
    {
        string noUpdate = Path.Combine(legacyFolder, "no-update");
        if (File.Exists(noUpdate))
        {
            CheckForUpdates.Value = false;
            CheckForModUpdates.Value = false;
            LogFile.Write("update checks are turned off in Settings > TorpediaML, as TorpediaML\\no-update asked");
            if (own.Save())
            {
                Delete(noUpdate);
            }
        }
        string skipped = Path.Combine(legacyFolder, "skipped-version");
        if (File.Exists(skipped))
        {
            try
            {
                string tag = File.ReadAllText(skipped).Trim();
                if (Updater.ParseTag(tag) is null)
                {
                    LogFile.Warn("TorpediaML\\skipped-version holds no version and is ignored");
                }
                else
                {
                    SkippedVersion.Value = tag;
                    LogFile.Write($"TorpediaML {tag} stays skipped, as TorpediaML\\skipped-version asked");
                }
            }
            catch (Exception e)
            {
                LogFile.Warn("TorpediaML\\skipped-version could not be read: " + e.Message);
                return;
            }
            if (own.Save())
            {
                Delete(skipped);
            }
        }
    }

    private static void Delete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception e)
        {
            LogFile.Warn($"could not delete {path}: {e.Message}");
        }
    }

    // The game's rule for mod ids.
    [GeneratedRegex(@"^[a-z][a-z0-9._-]{2,63}\z")]
    private static partial Regex ModIdPattern();

    // Ids the game's rule allows that Windows cannot use as a file name: a device name, alone or before an extension.
    // A trailing dot is checked apart, as Windows drops it and so joins the id to the one without it.
    [GeneratedRegex(@"^(con|prn|aux|nul|com[1-9]|lpt[1-9])(\.|\z)")]
    private static partial Regex ReservedNamePattern();
}
