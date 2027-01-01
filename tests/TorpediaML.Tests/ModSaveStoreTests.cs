using System.IO.Compression;
using System.Text;
using System.Xml.Linq;
using System.Xml.Serialization;

namespace TorpediaML.Tests;

public sealed class ModSaveStoreTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("torpediaml-").FullName;

    private readonly ModSaveStore _store = new();

    public void Dispose() => Directory.Delete(_folder, true);

    private static ModSaveStore Reload(ModSaveStore store) => ModSaveStore.Read(new MemoryStream(store.ToXml()!));

    private static ModSaveStore Read(string xml) => ModSaveStore.Read(new MemoryStream(Encoding.UTF8.GetBytes(xml)));

    private static string Written(ModSaveStore store) => Encoding.UTF8.GetString(store.ToXml()!);

    private static TankData Tank(int keepCount = 6) => new()
    {
        KeepCount = keepCount,
        Mode = Mode.Auto,
        Rules = [new Rule { Id = "a", Enabled = true, Note = "line\r\n<&> 鱼 🐟" }, new Rule { Id = "b" }],
    };

    [Test]
    public async Task A_class_survives_a_save()
    {
        _store.Set("fisheries", 524, Tank(-6));

        TankData loaded = Reload(_store).Get<TankData>("fisheries", 524)!;

        await Assert.That(loaded.KeepCount).IsEqualTo(-6);
        await Assert.That(loaded.Mode).IsEqualTo(Mode.Auto);
        await Assert.That(loaded.Rules.Select(rule => (rule.Id, rule.Enabled, rule.Note)))
            .IsEquivalentTo(Tank().Rules.Select(rule => (rule.Id, rule.Enabled, rule.Note)), CollectionOrdering.Matching);
    }

    [Test]
    public async Task A_save_loaded_and_saved_again_writes_the_same_bytes()
    {
        _store.Set("fisheries", 524, Tank());
        _store.Set("other", 7, new Label { Text = "a\r\nb\tc" });

        ModSaveStore once = Reload(_store);

        await Assert.That(Reload(once).ToXml()!).IsEquivalentTo(once.ToXml()!, CollectionOrdering.Matching);
        await Assert.That(once.ToXml()!).IsEquivalentTo(_store.ToXml()!, CollectionOrdering.Matching);
    }

    // No xsi or xsd namespace is written either.
    [Test]
    public async Task Data_is_written_as_the_game_lays_out_its_saves()
    {
        _store.Set("fisheries", 524, new TankData { KeepCount = 6, Mode = Mode.Auto, Rules = [new Rule { Id = "a", Enabled = true }] });

        await Assert.That(Written(_store).ReplaceLineEndings("\n")).IsEqualTo("""
            <?xml version="1.0" encoding="utf-8"?>
            <TorpediaML Format="1">
              <Mods>
                <Mod Id="fisheries">
                  <ThingData Id="524">
                    <TankData KeepCount="6" Mode="Auto">
                      <Rules>
                        <Rule Id="a" Enabled="true" />
                      </Rules>
                    </TankData>
                  </ThingData>
                </Mod>
              </Mods>
            </TorpediaML>
            """.ReplaceLineEndings("\n"));
    }

    [Test]
    [Arguments("")]
    [Arguments("  ")]
    [Arguments("a\r\nb\tc")]
    [Arguments("<b>&\"'")]
    public async Task Text_in_an_attribute_survives_a_save_exactly(string text)
    {
        _store.Set("fisheries", 1, new TankData { Rules = [new Rule { Id = text }] });

        await Assert.That(Reload(_store).Get<TankData>("fisheries", 1)!.Rules[0].Id).IsEqualTo(text);
    }

    [Test]
    public async Task The_root_name_of_the_class_names_its_element()
    {
        _store.Set("fisheries", 1, new Label { Text = "Tank" });

        await Assert.That(Written(_store)).Contains("<Name ");
        await Assert.That(Reload(_store).Get<Label>("fisheries", 1)!.Text).IsEqualTo("Tank");
    }

    [Test]
    public async Task The_store_keeps_the_data_as_it_was_set()
    {
        TankData tank = Tank();
        _store.Set("fisheries", 1, tank);
        tank.KeepCount = 9;
        _store.Get<TankData>("fisheries", 1)!.KeepCount = 10;

        await Assert.That(_store.Get<TankData>("fisheries", 1)!.KeepCount).IsEqualTo(6);
    }

    [Test]
    public async Task A_thing_holds_one_object_per_class()
    {
        _store.Set("fisheries", 1, Tank());
        _store.Set("fisheries", 1, new Label { Text = "Tank" });
        _store.Set("fisheries", 1, Tank(8));

        ModSaveStore loaded = Reload(_store);

        await Assert.That(loaded.Get<TankData>("fisheries", 1)!.KeepCount).IsEqualTo(8);
        await Assert.That(loaded.Get<Label>("fisheries", 1)!.Text).IsEqualTo("Tank");
        await Assert.That(XElement.Parse(Written(loaded)).Descendants("ThingData").Single().Elements().Count()).IsEqualTo(2);
    }

    [Test]
    public async Task Data_is_separate_per_mod_and_per_thing()
    {
        _store.Set("first", 1, Tank(1));
        _store.Set("second", 1, Tank(2));
        _store.Set("first", 2, Tank(3));

        ModSaveStore loaded = Reload(_store);

        await Assert.That(loaded.Get<TankData>("first", 1)!.KeepCount).IsEqualTo(1);
        await Assert.That(loaded.Get<TankData>("second", 1)!.KeepCount).IsEqualTo(2);
        await Assert.That(loaded.Get<TankData>("first", 2)!.KeepCount).IsEqualTo(3);
        await Assert.That(loaded.Get<TankData>("second", 2)).IsNull();
    }

    [Test]
    public async Task Data_that_does_not_match_the_class_reads_as_none_and_is_kept()
    {
        const string Entry = """<TorpediaML Format="1"><Mods><Mod Id="fisheries"><ThingData Id="1"><TankData KeepCount="many" /></ThingData></Mod></Mods></TorpediaML>""";
        ModSaveStore loaded = Read(Entry);

        await Assert.That(loaded.Get<TankData>("fisheries", 1)).IsNull();
        await Assert.That(XNode.DeepEquals(XElement.Parse(Written(loaded)), XElement.Parse(Entry))).IsTrue();
    }

    [Test]
    public async Task Data_of_a_mod_that_is_not_loaded_is_written_back()
    {
        ModSaveStore loaded = Read("""<TorpediaML Format="1"><Mods><Mod Id="absent"><ThingData Id="7"><Unknown Kept="yes"><Rule Id="a" /></Unknown></ThingData></Mod></Mods></TorpediaML>""");
        loaded.Set("present", 7, Tank());

        XElement saved = XElement.Parse(Written(Reload(loaded)));

        await Assert.That(saved.Descendants("Unknown").Single().ToString(SaveOptions.DisableFormatting)).IsEqualTo("""<Unknown Kept="yes"><Rule Id="a" /></Unknown>""");
    }

    [Test]
    [NotInParallel]
    public async Task Numbers_do_not_depend_on_the_players_language()
    {
        System.Globalization.CultureInfo before = System.Globalization.CultureInfo.CurrentCulture;
        try
        {
            System.Globalization.CultureInfo.CurrentCulture = new("de-DE");
            _store.Set("fisheries", 1, new TankData { Depth = 1.5f });
            System.Globalization.CultureInfo.CurrentCulture = new("en-GB");

            await Assert.That(Reload(_store).Get<TankData>("fisheries", 1)!.Depth).IsEqualTo(1.5f);
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentCulture = before;
        }
    }

    [Test]
    public async Task A_class_that_cannot_be_serialized_is_refused()
    {
        Assert.Throws<ArgumentException>(() => _store.Set("fisheries", 1, new NoConstructor(1)));
        Assert.Throws<ArgumentException>(() => _store.Set("fisheries", 1, new Hidden()));

        await Assert.That(_store.ToXml()).IsNull();
    }

    [Test]
    public async Task Text_a_save_cannot_hold_is_refused_and_leaves_the_rest_saveable()
    {
        _store.Set("fisheries", 1, new Label { Text = "Tank" });

        foreach (string text in new[] { "a\0b", "\ud800" })
        {
            Assert.Throws<ArgumentException>(() => _store.Set("fisheries", 1, new Label { Text = text }));
            Assert.Throws<ArgumentException>(() => _store.Set("fisheries", 1, new TankData { Rules = [new Rule { Note = text }] }));
        }

        await Assert.That(Reload(_store).Get<Label>("fisheries", 1)!.Text).IsEqualTo("Tank");
        await Assert.That(Reload(_store).Get<TankData>("fisheries", 1)).IsNull();
    }

    [Test]
    public async Task A_null_survives_a_save_only_where_the_save_can_say_so()
    {
        _store.Set("fisheries", 1, new Optional { Count = null, Marked = null, Plain = null, Attribute = null });

        Optional loaded = Reload(_store).Get<Optional>("fisheries", 1)!;

        await Assert.That(loaded.Count).IsNull();
        await Assert.That(loaded.Marked).IsNull();
        await Assert.That(loaded.Plain).IsEqualTo("default");
        await Assert.That(loaded.Attribute).IsEqualTo("default");
        Assert.Throws<ArgumentException>(() => _store.Set("fisheries", 1, new OptionalAttribute()));
    }

    [Test]
    public async Task A_thing_with_no_id_keeps_nothing()
    {
        _store.Set("fisheries", 0, Tank());

        await Assert.That(_store.Get<TankData>("fisheries", 0)).IsNull();
        await Assert.That(_store.ToXml()).IsNull();
    }

    [Test]
    public async Task Nothing_is_held_when_saves_cannot_carry_the_data()
    {
        ModSaveStore store = new(kept: false);

        store.Set("fisheries", 1, Tank());

        await Assert.That(store.ToXml()).IsNull();
        await Assert.That(store.Get<TankData>("fisheries", 1)).IsNull();
    }

    [Test]
    public async Task An_entry_in_a_newer_format_is_written_back_unchanged()
    {
        const string Entry = "<TorpediaML  Format='2'>\r\n\t<Mods><Mod Id='fisheries'><ThingData Id='a-1' ><TankData KeepCount='6'/></ThingData></Mod></Mods>\n</TorpediaML>\n\n";
        ModSaveStore loaded = Read(Entry);

        loaded.Set("fisheries", 1, Tank());

        await Assert.That(loaded.Get<TankData>("fisheries", 1)).IsNull();
        await Assert.That(loaded.ToXml()!).IsEquivalentTo(Encoding.UTF8.GetBytes(Entry), CollectionOrdering.Matching);
    }

    [Test]
    public async Task An_entry_in_another_layout_reads_as_empty()
    {
        ModSaveStore loaded = Read("""<TorpediaML Version="1"><Mod Id="fisheries"><Thing Id="524"><Value Key="keepCount">6</Value></Thing></Mod></TorpediaML>""");

        await Assert.That(loaded.ToXml()).IsNull();
    }

    [Test]
    public async Task The_entry_is_written_before_the_zips_own_Finish_and_no_other()
    {
        List<HarmonyLib.CodeInstruction> code = SaveDataHooks.WithWriteEntry(
        [
            new(System.Reflection.Emit.OpCodes.Call, typeof(Other).GetMethod("Finish")),
            new(System.Reflection.Emit.OpCodes.Ldloc_1),
            new(System.Reflection.Emit.OpCodes.Callvirt, typeof(Zip).GetMethod("Finish")),
        ], typeof(Zip));

        await Assert.That(code.Count).IsEqualTo(6);
        await Assert.That(code[2].opcode).IsEqualTo(System.Reflection.Emit.OpCodes.Dup);
        await Assert.That(code[5].operand).IsEqualTo(typeof(Zip).GetMethod("Finish"));
    }

    [Test]
    public void A_save_method_with_no_zip_Finish_is_refused() =>
        Assert.Throws<MissingMethodException>(() => SaveDataHooks.WithWriteEntry([new(System.Reflection.Emit.OpCodes.Call, typeof(Other).GetMethod("Finish"))], typeof(Zip)));

    // As in the game's zip library, where the zip inherits its Finish.
    private sealed class Zip : ZipBase;

    private class ZipBase
    {
        public void Finish()
        {
        }
    }

    private static class Other
    {
        public static void Finish()
        {
        }
    }

    [Test]
    [Arguments("<TorpediaML")]
    [Arguments("""<TorpediaML Format="1"><Mods><Mod Id="m"><ThingData Id="x" /></Mod></Mods></TorpediaML>""")]
    [Arguments("""<TorpediaML Format="1"><Mods><Mod><ThingData Id="1" /></Mod></Mods></TorpediaML>""")]
    [Arguments("""<TorpediaML Format="1"><Mods><Mod Id="m"><ThingData Id="99999999999999999999" /></Mod></Mods></TorpediaML>""")]
    [Arguments("""<TorpediaML Format="x" />""")]
    [Arguments("")]
    public async Task A_damaged_entry_is_written_back_unchanged(string xml)
    {
        ModSaveStore loaded = Read(xml);

        loaded.Set("m", 1, Tank());

        await Assert.That(loaded.Get<TankData>("m", 1)).IsNull();
        await Assert.That(Written(loaded)).IsEqualTo(xml);
    }

    [Test]
    public async Task A_save_with_no_entry_loads_with_no_values()
    {
        string path = Path.Combine(_folder, "world.save");
        using (ZipArchive zip = ZipFile.Open(path, ZipArchiveMode.Create))
        {
            zip.CreateEntry("GridBase.xml");
        }

        await Assert.That(SaveDataHooks.Read(path).ToXml()).IsNull();
    }

    public enum Mode
    {
        Manual,
        Auto,
    }

    public sealed class TankData
    {
        [XmlAttribute]
        public int KeepCount { get; set; }

        [XmlAttribute]
        public Mode Mode { get; set; }

        [XmlAttribute]
        [System.ComponentModel.DefaultValue(0f)]
        public float Depth { get; set; }

        [XmlArray("Rules")]
        [XmlArrayItem("Rule")]
        public List<Rule> Rules { get; set; } = [];
    }

    public sealed class Rule
    {
        [XmlAttribute]
        public string Id { get; set; } = "";

        [XmlAttribute]
        public bool Enabled { get; set; }

        public string? Note { get; set; }
    }

    [XmlRoot("Name")]
    public sealed class Label
    {
        [XmlAttribute]
        public string Text { get; set; } = "";
    }

    public sealed class Optional
    {
        public int? Count { get; set; } = 4;

        [XmlElement(IsNullable = true)]
        public string? Marked { get; set; } = "default";

        public string? Plain { get; set; } = "default";

        [XmlAttribute]
        public string? Attribute { get; set; } = "default";
    }

    public sealed class OptionalAttribute
    {
        [XmlAttribute]
        public int? Count { get; set; }
    }

    public sealed class NoConstructor(int value)
    {
        public int Value { get; set; } = value;
    }

    private sealed class Hidden;
}
