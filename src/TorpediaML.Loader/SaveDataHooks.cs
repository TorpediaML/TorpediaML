using System.IO.Compression;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using HarmonyLib;

namespace TorpediaML;

/// <summary>
/// Keeps mod values in the game's saves, as an entry of the save zip that the game itself never reads. Game types are
/// reached by name. No hook lets an exception out, so a fault here never stops the game's own save or load.
/// </summary>
internal static class SaveDataHooks
{
    internal const string EntryName = "TorpediaML.GridBase.xml";

    // The entry of each save being written, by the SubmarineData the game took in the same snapshot. The zip is written
    // later on another thread, when the values may have changed.
    private static readonly ConditionalWeakTable<object, byte[]> _snapshots = [];

    // The values of the save being loaded, from when its file is read until the game has cleared the old world.
    private static ModSaveStore? _loading;

    private static MethodInfo? _loadFailed;

    private static MethodInfo? _putNextEntry;

    private static FieldInfo? _filePath;

    private static FieldInfo? _saveSubmarineData;

    private static FieldInfo? _threadSubmarineData;

    private static bool _installed;

    /// <summary>
    /// The values of the world being played. Until every hook is in place it keeps none, as values that are not cleared
    /// with the world would reach the things of the next one.
    /// </summary>
    public static ModSaveStore Store { get; private set; } = new(kept: false);

    public static void Install()
    {
        // All found before any is patched, so a game without one of them runs with none.
        MethodInfo writeZip = Find("Torpedia.CompressedGameSave+CompressThread:WriteZip");
        MethodInfo serialize = Find("Torpedia.GameSave:SerializeData");
        // ProcessLoad, which it calls, does the work, but Harmony cannot rebuild that method's exception filter.
        MethodInfo load = Find("Torpedia.XmlSaveLoad:ContinueLoad");
        MethodInfo cleanUp = Find("Torpedia.GameManager:CleanUpGame");
        // The zip library is not referenced, so its types are taken from the game's code. PutNextEntry also has an overload
        // that is not public, so a lookup by name alone is ambiguous.
        Type zip = Find("Torpedia.CompressedGameSave+CompressThread:AddEntry").GetParameters()[0].ParameterType;
        _putNextEntry = zip.GetMethods().Single(method => method.Name == "PutNextEntry");
        _loadFailed = AccessTools.PropertyGetter("Torpedia.LoadReport:Failed") ?? throw new MissingMethodException("Torpedia.LoadReport.Failed was not found.");

        // A save's missing path would read as a save that has none, which keeps the current world's values.
        _filePath = FindField("Torpedia.GameSave", "FilePath");
        _saveSubmarineData = FindField("Torpedia.GameSave", "SubmarineData");
        _threadSubmarineData = FindField("Torpedia.CompressedGameSave+CompressThread", "SubmarineData");

        Harmony harmony = new("TorpediaML");
        // Loading before saving, so if one fails no save is given values that belong to another world.
        harmony.Patch(cleanUp, postfix: Hook(nameof(AfterCleanUpGame)));
        harmony.Patch(load, prefix: Hook(nameof(BeforeContinueLoad)));
        harmony.Patch(serialize, postfix: Hook(nameof(AfterSerializeData)));
        harmony.Patch(writeZip, transpiler: Hook(nameof(InsertWriteEntry)));
        _installed = true;
        Store = new ModSaveStore();
    }

    private static MethodInfo Find(string method) =>
        AccessTools.Method(method) ?? throw new MissingMethodException($"{method} was not found.");

    private static FieldInfo FindField(string type, string field) =>
        AccessTools.Field(AccessTools.TypeByName(type), field) ?? throw new MissingFieldException(type, field);

    private static HarmonyMethod Hook(string name) => new(typeof(SaveDataHooks), name);

    private static void AfterSerializeData(object __0)
    {
        try
        {
            if (Store.ToXml() is byte[] xml)
            {
                _snapshots.AddOrUpdate(_saveSubmarineData!.GetValue(__0)!, xml);
            }
        }
        catch (Exception e)
        {
            LogFile.Error("mod values are missing from this save: " + e);
        }
    }

    // Calls WriteEntry(zip, this) before zip.Finish(), when the game's own entries are written.
    private static IEnumerable<CodeInstruction> InsertWriteEntry(IEnumerable<CodeInstruction> instructions) =>
        WithWriteEntry(instructions, _putNextEntry!.DeclaringType!);

    internal static List<CodeInstruction> WithWriteEntry(IEnumerable<CodeInstruction> instructions, Type zip)
    {
        List<CodeInstruction> code = [.. instructions];
        // Only a Finish of the zip, which it may inherit, has the zip on the stack for the inserted call to take.
        int finish = code.FindIndex(instruction => instruction.operand is MethodInfo { Name: "Finish" } method && method.DeclaringType!.IsAssignableFrom(zip));
        if (finish < 0)
        {
            throw new MissingMethodException("The end of the save zip was not found in WriteZip.");
        }
        code.InsertRange(finish,
        [
            new CodeInstruction(OpCodes.Dup),
            new CodeInstruction(OpCodes.Ldarg_0),
            new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(SaveDataHooks), nameof(WriteEntry))),
        ]);
        return code;
    }

    private static void WriteEntry(Stream zip, object thread)
    {
        try
        {
            if (_snapshots.TryGetValue(_threadSubmarineData!.GetValue(thread)!, out byte[]? xml))
            {
                _putNextEntry!.Invoke(zip, [Activator.CreateInstance(_putNextEntry.GetParameters()[0].ParameterType, EntryName)]);
                zip.Write(xml);
            }
        }
        catch (Exception e)
        {
            LogFile.Error("mod values are missing from this save: " + e);
        }
    }

    private static void BeforeContinueLoad(object __0)
    {
        string? path = null;
        try
        {
            path = (string?)_filePath!.GetValue(__0);
            // The game's savecheck command loads the world it is in from memory, with no file and the same ids.
            _loading = string.IsNullOrEmpty(path) ? Store : Read(path);
        }
        catch (Exception e)
        {
            _loading = null;
            LogFile.Error($"the mod values in {path} could not be read, so mods start with their defaults: {e.Message}");
        }
    }

    internal static ModSaveStore Read(string path)
    {
        using ZipArchive zip = ZipFile.OpenRead(path);
        if (zip.GetEntry(EntryName) is not ZipArchiveEntry entry)
        {
            return new ModSaveStore();
        }
        using Stream stream = entry.Open();
        return ModSaveStore.Read(stream);
    }

    // The game restarts its thing ids here, on the way to a loaded save, a new game or the menu, so the old values must
    // not outlive it. A failed load comes here too, and the values read for it belong to no world.
    private static void AfterCleanUpGame()
    {
        if (!_installed)
        {
            return;
        }
        Store = _loading is not null && _loadFailed!.Invoke(null, null) is false ? _loading : new ModSaveStore();
        _loading = null;
    }
}
