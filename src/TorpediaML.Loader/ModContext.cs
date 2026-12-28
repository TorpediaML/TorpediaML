using HarmonyLib;

namespace TorpediaML;

/// <summary>
/// What TorpediaML gives a code mod in <see cref="ITorpediaMod.OnLoad"/>.
/// </summary>
public sealed class ModContext
{
    internal ModContext(string modId, string name, string modDirectory)
    {
        ModId = modId;
        ModDirectory = modDirectory;
        Harmony = new Harmony(modId);
        Settings = SettingsManager.For(modId, name);
        SaveData = new ModSaveData(modId);
    }

    /// <summary>
    /// The id from the mod's mod.toml.
    /// </summary>
    public string ModId { get; }

    /// <summary>
    /// The mod's folder, the one holding mod.toml.
    /// </summary>
    public string ModDirectory { get; }

    /// <summary>
    /// A Harmony instance whose id is the mod id.
    /// </summary>
    public Harmony Harmony { get; }

    /// <summary>
    /// This mod's settings, which players change in the game's Settings window under Mod settings.
    /// </summary>
    public ModSettings Settings { get; }

    /// <summary>
    /// This mod's own values for things, kept in the player's save.
    /// </summary>
    public ModSaveData SaveData { get; }

    /// <summary>
    /// A folder for this mod's own files, outside the mod folder, so they outlive an update or a reinstall of the mod.
    /// Created when read.
    /// </summary>
    public string DataDirectory => Directory.CreateDirectory(SettingsManager.DataDirectory(ModId)).FullName;

    /// <summary>
    /// Writes an Info line to TorpediaML.log, tagged with the mod id.
    /// </summary>
    public void Log(string message) => LogFile.Write(message, ModId);

    /// <summary>
    /// Writes a Warn line to TorpediaML.log, tagged with the mod id.
    /// </summary>
    public void LogWarning(string message) => LogFile.Warn(message, ModId);

    /// <summary>
    /// Writes an Error line to TorpediaML.log, tagged with the mod id.
    /// </summary>
    public void LogError(string message) => LogFile.Error(message, ModId);

    /// <summary>
    /// Lets XML defs use <paramref name="tag"/> to create <paramref name="defType"/>. The type must derive from a def type
    /// the game already stores, such as ThingDef.
    /// </summary>
    /// <exception cref="InvalidOperationException"><paramref name="tag"/> is a game tag or another mod already registered it.</exception>
    public void RegisterDefTag(string tag, Type defType) => Loader.AddDefTag(tag, defType);
}
