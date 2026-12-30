using System.Linq.Expressions;
using System.Reflection;
using System.Xml.Serialization;
using Brutal.ImGuiApi.Abstractions;
using HarmonyLib;
using Torpedia;
using Torpedia.App;
using Torpedia.Commands;
using TorpediaML;

namespace SaveTest;

/// <summary>
/// A code mod that keeps a data class for a thing in the save, driven by the in-game tests through console commands.
/// </summary>
public sealed class SaveTestMod : ITorpediaMod
{
    private static ModSaveData _data = null!;

    public void OnLoad(ModContext context)
    {
        _data = context.SaveData;
        context.Harmony.PatchAll(typeof(SaveTestMod).Assembly);
        foreach (MethodInfo method in typeof(SaveTestMod).GetMethods(BindingFlags.Static | BindingFlags.NonPublic))
        {
            if (method.GetCustomAttribute<TerminalActionAttribute>() is not null)
            {
                Type type = Expression.GetDelegateType([.. method.GetParameters().Select(parameter => parameter.ParameterType), typeof(void)]);
                GameConsole.Terminal.Register(method.CreateDelegate(type), this);
            }
        }
    }

    private static void Say(string text) => Brutal.Logging.DefaultCategory.Log.Info("save data test: " + text, nameof(Say), nameof(SaveTestMod), 0);

    private static TankData Load(Thing thing) => _data.Get<TankData>(thing) ?? new TankData();

    [TerminalAction("savedatafirst", "print the id of the vessel's first device or crew member, or the first item: savedatafirst <device|crew|item>")]
    private static void First(string kind)
    {
        Thing thing = kind switch
        {
            "device" => GameManager.PlayerSubmarine.Devices[0],
            "crew" => GameManager.PlayerSubmarine.Crew[0],
            _ => Items.DensePool.AtSlot(Items.DensePool.ActiveSlots[0]),
        };
        Say($"{kind} {thing.ReferenceId}");
    }

    [TerminalAction("savedatawhat", "print what a thing is: savedatawhat <thing id>")]
    private static void What(long thing) =>
        Say($"{thing} is {(Thing.Referencables.TryGetValue(thing, out Thing found) ? $"{found.GetType().Name} {found.DefId}" : "gone")}");

    [TerminalAction("savedataset", "keep a number for a thing: savedataset <thing id> <value>")]
    private static void Set(long thing, int value)
    {
        TankData data = Load(Thing.Referencables[thing]);
        data.Count = value;
        _data.Set(Thing.Referencables[thing], data);
        Say($"set {thing} to {value}");
    }

    [TerminalAction("savedataget", "print the number kept for a thing: savedataget <thing id>")]
    private static void Get(long thing) => Say($"{thing} holds {Load(Thing.Referencables[thing]).Count}");

    [TerminalAction("savedatasetrules", "keep a nested list for a thing: savedatasetrules <thing id> <depth>")]
    private static void SetRules(long thing, int depth)
    {
        TankData data = Load(Thing.Referencables[thing]);
        data.Rules = [new Rule { Id = "a", When = new When { Above = depth } }];
        _data.Set(Thing.Referencables[thing], data);
        Say($"set rules of {thing}");
    }

    [TerminalAction("savedatarules", "print the rules kept for a thing: savedatarules <thing id>")]
    private static void Rules(long thing) =>
        Say($"{thing} rules {string.Join(" ", Load(Thing.Referencables[thing]).Rules.Select(rule => $"{rule.Id} above {rule.When?.Above}"))}");

    [TerminalAction("savedataplay", "count some minutes as played, for the autosave timer: savedataplay <minutes>")]
    private static void Play(int minutes)
    {
        PlayTime.Reset(PlayTime.Seconds + minutes * 60);
        Say($"played {minutes} minutes");
    }

    // A mod's own device reads its values here while the save loads.
    [HarmonyPatch(typeof(Device), nameof(Device.DeserializeSave))]
    private static class ReadWhileLoading
    {
        private static void Postfix(Device __instance)
        {
            if (_data.Get<TankData>(__instance) is { } data)
            {
                Say($"{__instance.ReferenceId} loading with {data.Count}");
            }
        }
    }
}

public sealed class TankData
{
    [XmlAttribute]
    public int Count { get; set; } = -1;

    [XmlArray("Rules")]
    [XmlArrayItem("Rule")]
    public List<Rule> Rules { get; set; } = [];
}

public sealed class Rule
{
    [XmlAttribute]
    public string Id { get; set; } = "";

    public When? When { get; set; }
}

public sealed class When
{
    [XmlAttribute]
    public int Above { get; set; }
}
