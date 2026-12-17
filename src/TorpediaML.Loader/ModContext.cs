using HarmonyLib;

namespace TorpediaML;

/// <summary>
/// What TorpediaML gives a code mod in <see cref="ITorpediaMod.OnLoad"/>.
/// </summary>
public sealed class ModContext
{
    internal ModContext(string modId, string modDirectory)
    {
        ModId = modId;
        ModDirectory = modDirectory;
        Harmony = new Harmony(modId);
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
    /// Writes a line to TorpediaML.log, prefixed with the mod id.
    /// </summary>
    public void Log(string message) => LogFile.Write($"[{ModId}] {message}");

    /// <summary>
    /// Lets XML defs use <paramref name="tag"/> to create <paramref name="defType"/>. The type must derive from a def type
    /// the game already stores, such as ThingDef.
    /// </summary>
    /// <exception cref="InvalidOperationException"><paramref name="tag"/> is a game tag or another mod already registered it.</exception>
    public void RegisterDefTag(string tag, Type defType) => Loader.AddDefTag(tag, defType);
}
