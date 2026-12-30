using System.Collections;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using HarmonyLib;

namespace TorpediaML;

/// <summary>
/// Patches the game's mod boot so that, once the mod list is read, each enabled mod's code is loaded and its
/// <see cref="ITorpediaMod"/> types are called. Game types are reached by name so this assembly needs none of them
/// at build time.
/// </summary>
internal static class Loader
{
    // Folders searched for assemblies the game cannot find itself: the TorpediaML folder, which holds Harmony, then the
    // Code folder of each mod as it loads.
    private static readonly List<string> _probeDirectories =
    [
        Path.GetDirectoryName(typeof(Loader).Assembly.Location) ?? throw new InvalidOperationException("The TorpediaML folder was not found."),
    ];

    // The def types mods have registered, by XML tag.
    private static readonly Dictionary<string, Type> _defTags = new(StringComparer.Ordinal);

    private static Type? _defTypeBinding;

    private static MethodInfo? _tryFindByTag;

    // The mods installed at this start that the manifest does not enable yet.
    private static List<string> _added = [];

    public static void Start()
    {
        Assembly game = Assembly.Load(new AssemblyName("Torpedia"));
        string? gameVersion = game.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        LogFile.Start($"TorpediaML {Updater.Current} on Torpedia {gameVersion}");
        SettingsManager.Start(game);
        // Before the game scans its mods, and before any mod file is loaded and locked.
        _added = ModInstall.Apply(ModInstall.UpdatesRoot, SettingsManager.ModsFolder, message => LogFile.Write(message), message => LogFile.Warn(message));

        // Harmony and mod dependencies are not on the game's probing path. This must be in place before any method
        // that touches a Harmony type is compiled, so those live in separate NoInlining methods.
        AssemblyLoadContext.Default.Resolving += Resolve;
        AppDomain.CurrentDomain.UnhandledException += ModdedMark.OnUnhandledException;
        try
        {
            if (OperatingSystem.IsLinux())
            {
                JitLocator.Install(Path.Combine(_probeDirectories[0], "libclrjit.so"));
            }
            Patch(game);
        }
        finally
        {
            StartSettingsTabs();
            StartSaveData();
            // Also after a failed patch, so a loader broken by a game update can still offer its fix.
            StartUpdater();
        }
    }

    // Separate and guarded so that a game without the expected tab row only goes without the two Settings tabs. The
    // buttons need the tabs, as only the tabs hold edits.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void StartSettingsTabs()
    {
        try
        {
            ModSettingsTabs.Install();
            ModSettingsTabs.InstallButtons();
        }
        catch (Exception e)
        {
            LogFile.Error("the TorpediaML and Mod settings tabs are unavailable: " + e.Message);
        }
    }

    // Separate and guarded so that a game whose save code has changed only goes without mod values in saves.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void StartSaveData()
    {
        try
        {
            SaveDataHooks.Install();
        }
        catch (Exception e)
        {
            LogFile.Error("mod values are not kept in saves: " + e.GetBaseException().Message);
        }
    }

    // Separate and guarded so that nothing in the updater, including a game type it cannot find, affects mod loading.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void StartUpdater()
    {
        try
        {
            Updater.Start();
        }
        catch (Exception e)
        {
            LogFile.Error("update check did not start: " + e);
        }
    }

    internal static void AddDefTag(string tag, Type defType)
    {
        if (_defTags.ContainsKey(tag))
        {
            throw new InvalidOperationException($"Def tag <{tag}> is already registered by a mod.");
        }
        if (_tryFindByTag?.DeclaringType is not Type defTypes)
        {
            throw new InvalidOperationException("Def tags can be registered only after TorpediaML has patched the game.");
        }
        // Runs the game's own lookup: the prefix passes through because the tag is not registered.
        object?[] args = [tag, null];
        if (_tryFindByTag.Invoke(Activator.CreateInstance(defTypes), args) is true)
        {
            throw new InvalidOperationException($"Def tag <{tag}> is already a game tag.");
        }
        _defTags.Add(tag, defType);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void Patch(Assembly game)
    {
        Type manifest = GameType(game, "Torpedia.ModSystem.ModManifest");
        Type reconcile = typeof(Func<,,,>).MakeGenericType(typeof(string), typeof(string), manifest, manifest);
        _defTypeBinding = GameType(game, "Torpedia.ModSystem.DefTypeBinding");
        _tryFindByTag = AccessTools.Method(GameType(game, "Torpedia.ModSystem.DefTypes"), "TryFindByTag");

        Harmony harmony = new("TorpediaML");
        harmony.Patch(
            AccessTools.Method(GameType(game, "Torpedia.ModSystem.ModBoot"), "ReadManifestFailSafe", [typeof(string), typeof(string), reconcile]),
            postfix: new HarmonyMethod(typeof(Loader), nameof(OnManifestRead)));
        harmony.Patch(_tryFindByTag, prefix: new HarmonyMethod(typeof(Loader), nameof(OnFindByTag)));
        harmony.Patch(
            AccessTools.Method(GameType(game, "Torpedia.ModSystem.DefFile"), "TagOf"),
            prefix: new HarmonyMethod(typeof(Loader), nameof(OnTagOf)));
        LogFile.Write("patched the game's mod boot");

        // Last, so the main menu never says TorpediaML is enabled when a patch above failed.
        VersionLabel.Show();
    }

    private static Type GameType(Assembly game, string name) =>
        game.GetType(name) ?? throw new TypeLoadException($"{name} was not found in this version of the game.");

    private static void OnManifestRead(string modsRoot, string manifestPath, object __result)
    {
        try
        {
            LoadMods(modsRoot, manifestPath, __result);
        }
        catch (Exception e)
        {
            LogFile.Error("code mods were not loaded: " + e);
        }
    }

    // A prefix, not a postfix: Harmony copies __args back into the out binding after the patch runs, which in a
    // postfix would overwrite the binding the game found. Registered tags never shadow game tags (see AddDefTag).
    private static bool OnFindByTag(string tag, object?[] __args, ref bool __result)
    {
        if (_defTypeBinding is null || !_defTags.TryGetValue(tag, out Type? defType))
        {
            return true;
        }
        __args[1] = Activator.CreateInstance(_defTypeBinding, tag, defType);
        __result = true;
        return false;
    }

    // The game asks for the tag of a def type when it checks a def and when it resolves a def's window. Its own table
    // holds only game types and throws for any other, so mod def types are answered here.
    private static bool OnTagOf(Type type, ref string __result)
    {
        foreach ((string tag, Type defType) in _defTags)
        {
            if (defType == type)
            {
                __result = tag;
                return false;
            }
        }
        return true;
    }

    // The manifest and the scan result are game types, so their members are read by name.
    private static void LoadMods(string modsRoot, string manifestPath, object manifest)
    {
        object? scan = AccessTools.Method("Torpedia.ModSystem.ContentLibrary:ScanUserMods").Invoke(null, [modsRoot]);
        GameMods.ManifestFile = (modsRoot, manifestPath);
        if (_added.Count > 0)
        {
            // The game lists a mod it has not seen last and disabled, and has already written the manifest file.
            try
            {
                GameMods.Place(manifest, manifestPath, _added, scan!);
                LogFile.Write($"enabled the newly installed {string.Join(", ", _added)}");
            }
            catch (Exception e)
            {
                LogFile.Error($"the newly installed {string.Join(", ", _added)} could not be enabled; enable them in the game's mod list: {e}");
            }
            _added = [];
        }

        List<(string Id, bool Enabled)> entries = [];
        foreach (object entry in (IEnumerable)Traverse.Create(manifest).Property("Mods").GetValue())
        {
            Traverse traverse = Traverse.Create(entry);
            entries.Add((traverse.Property<string>("Id").Value, traverse.Field<bool>("Enabled").Value));
        }

        Dictionary<string, string> folders = new(StringComparer.Ordinal);
        Dictionary<string, string> names = new(StringComparer.Ordinal);
        foreach (object mod in (IEnumerable)Traverse.Create(scan).Field("Valid").GetValue())
        {
            Traverse traverse = Traverse.Create(mod);
            string id = traverse.Field<string>("Id").Value;
            folders[id] = traverse.Field<string>("DirectoryPath").Value;
            names[id] = traverse.Field<string>("Name").Value;
        }

        ModUpdates.Start(entries, folders, scan!);
        List<CodeMod> mods = ModDiscovery.Find(entries, folders);
        LogFile.Write($"{mods.Count} enabled code mod(s) in {modsRoot}");
        // Names every enabled code mod, also one whose code is refused below, as the game still loads its XML.
        ModdedMark.Write(mods.ConvertAll(mod => mod.Id));
        Version loader = typeof(Loader).Assembly.GetName().Version!;
        // The game does not load such a mod's content either.
        HashSet<string> unmet = ModInstall.Unmet(
            GameMods.Enabled(scan!, entries).Values, entries.Where(entry => entry.Enabled).Select(entry => entry.Id));
        foreach (CodeMod mod in mods)
        {
            if (unmet.Contains(mod.Id))
            {
                LogFile.Error($"{mod.Id}: its code was not loaded. A mod it requires is not enabled or cannot load.");
                continue;
            }
            if (ModInstall.LoadRefusal(mod, Updater.Current, loader) is string refusal)
            {
                LogFile.Error($"{mod.Id}: its code was not loaded. {refusal}");
                continue;
            }
            Load(mod, names[mod.Id] is { Length: > 0 } name ? name : mod.Id);
        }
    }

    // Creates and calls every public ITorpediaMod class in the mod's DLLs. A failure is logged and ends the loading of
    // this mod only.
    private static void Load(CodeMod mod, string name)
    {
        lock (_probeDirectories)
        {
            _probeDirectories.Add(Path.Combine(mod.Directory, "Code"));
        }
        try
        {
            ModContext context = new(mod.Id, name, mod.Directory);
            foreach (string dll in mod.Dlls)
            {
                Assembly assembly = AssemblyLoadContext.Default.LoadFromAssemblyPath(dll);
                foreach (Type type in assembly.GetExportedTypes())
                {
                    if (type.IsClass && !type.IsAbstract && typeof(ITorpediaMod).IsAssignableFrom(type)
                        && Activator.CreateInstance(type) is ITorpediaMod instance)
                    {
                        instance.OnLoad(context);
                        LogFile.Write($"{mod.Id}: {type.FullName}.OnLoad ran");
                    }
                }
            }
        }
        catch (Exception e)
        {
            LogFile.Error($"{mod.Id} failed to load and was skipped: {e}");
        }
    }

    private static Assembly? Resolve(AssemblyLoadContext context, AssemblyName name)
    {
        lock (_probeDirectories)
        {
            foreach (string directory in _probeDirectories)
            {
                string path = Path.Combine(directory, name.Name + ".dll");
                if (File.Exists(path))
                {
                    return context.LoadFromAssemblyPath(path);
                }
            }
        }
        return null;
    }
}
