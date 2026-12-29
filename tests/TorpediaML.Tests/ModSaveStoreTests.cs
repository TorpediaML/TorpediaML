using System.IO.Compression;
using System.Text;
using System.Xml.Linq;

namespace TorpediaML.Tests;

public sealed class ModSaveStoreTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("torpediaml-").FullName;

    private readonly ModSaveStore _store = new();

    public void Dispose() => Directory.Delete(_folder, true);

    private static ModSaveStore Reload(ModSaveStore store) => ModSaveStore.Read(new MemoryStream(store.ToXml()!));

    private static ModSaveStore Read(string xml) => ModSaveStore.Read(new MemoryStream(Encoding.UTF8.GetBytes(xml)));

    private static string Written(ModSaveStore store) => Encoding.UTF8.GetString(store.ToXml()!);

    private static XElement Rules() => new("Rules",
        new XElement("Rule", new XAttribute("Id", "a"), new XAttribute("Enabled", "true"),
            new XElement("When", new XAttribute("Signal", "Depth"), new XAttribute("Above", 40))),
        new XElement("Rule", new XAttribute("Id", "b"), "note\r\n<&>"));

    [Test]
    public async Task Each_kind_of_value_survives_a_save()
    {
        _store.Set("fisheries", 524, "count", -6);
        _store.Set("fisheries", 524, "speed", 0.1f);
        _store.Set("fisheries", 524, "on", true);
        _store.Set("fisheries", 524, "name", "Tank");

        ModSaveStore loaded = Reload(_store);

        await Assert.That(loaded.Get("fisheries", 524, "count", 0)).IsEqualTo(-6);
        await Assert.That(loaded.Get("fisheries", 524, "speed", 0f)).IsEqualTo(0.1f);
        await Assert.That(loaded.Get("fisheries", 524, "on", false)).IsTrue();
        await Assert.That(loaded.Get("fisheries", 524, "name", "")).IsEqualTo("Tank");
    }

    [Test]
    [Arguments("")]
    [Arguments("  ")]
    [Arguments("a\r\nb\tc")]
    [Arguments("<b>&\"'")]
    [Arguments("Größe 鱼 🐟")]
    public async Task Text_survives_a_save_exactly(string text)
    {
        _store.Set("fisheries", 1, "k", text);

        await Assert.That(Reload(_store).Get("fisheries", 1, "k", "missing")).IsEqualTo(text);
    }

    [Test]
    public async Task A_nested_element_survives_a_save()
    {
        _store.Set("fisheries", 524, "Rules", Rules());

        XElement? loaded = Reload(_store).Get("fisheries", 524, "Rules");

        await Assert.That(XNode.DeepEquals(loaded, Rules())).IsTrue();
    }

    [Test]
    public async Task A_save_loaded_and_saved_again_writes_the_same_bytes()
    {
        _store.Set("fisheries", 524, "KeepCount", 6);
        _store.Set("fisheries", 524, "Rules", Rules());
        _store.Set("fisheries", 524, "Name", "a\r\nb\tc");
        _store.Set("other", 7, "Empty", new XElement("Empty", ""));

        ModSaveStore once = Reload(_store);

        await Assert.That(Reload(once).ToXml()!).IsEquivalentTo(once.ToXml()!, CollectionOrdering.Matching);
        await Assert.That(once.ToXml()!).IsEquivalentTo(_store.ToXml()!, CollectionOrdering.Matching);
    }

    [Test]
    public async Task Values_are_written_as_the_game_lays_out_its_saves()
    {
        _store.Set("fisheries", 524, "KeepCount", 6);
        _store.Set("fisheries", 524, "AutoFeed", true);
        _store.Set("fisheries", 524, "Rules", new XElement("Rules"));

        await Assert.That(Written(_store).ReplaceLineEndings("\n")).IsEqualTo("""
            <?xml version="1.0" encoding="utf-8"?>
            <TorpediaML Format="2">
              <Mods>
                <Mod Id="fisheries">
                  <ThingData Id="524" KeepCount="6" AutoFeed="true">
                    <Rules />
                  </ThingData>
                </Mod>
              </Mods>
            </TorpediaML>
            """.ReplaceLineEndings("\n"));
    }

    [Test]
    public async Task A_preview_entry_is_read_and_written_in_the_current_form()
    {
        ModSaveStore loaded = Read("""
            <TorpediaML Version="1">
              <Mod Id="fisheries">
                <Thing Id="524">
                  <Value Key="keepCount">6</Value>
                  <Value Key="rules">{"Id":"a"}</Value>
                  <Value Key="not a name">1</Value>
                  <Value Key="Id">2</Value>
                </Thing>
                <Thing Id="525">
                  <Value Key="xmlns">3</Value>
                </Thing>
              </Mod>
            </TorpediaML>
            """);

        XElement root = XElement.Parse(Written(loaded));

        await Assert.That(XNode.DeepEquals(root, XElement.Parse("""<TorpediaML Format="2"><Mods><Mod Id="fisheries"><ThingData Id="524" keepCount="6" rules="{&quot;Id&quot;:&quot;a&quot;}" /></Mod></Mods></TorpediaML>"""))).IsTrue();
        await Assert.That(loaded.Get("fisheries", 524, "keepCount", 0)).IsEqualTo(6);
    }

    [Test]
    [Arguments("")]
    [Arguments("two words")]
    [Arguments("1st")]
    [Arguments("a:b")]
    [Arguments("a\0b")]
    [Arguments("xmlns")]
    [Arguments("Id")]
    public async Task A_bad_key_is_refused(string key)
    {
        Assert.Throws<ArgumentException>(() => _store.Set("fisheries", 1, key, 1));
        Assert.Throws<ArgumentException>(() => _store.Set("fisheries", 1, key, new XElement("Rules")));

        await Assert.That(_store.ToXml()).IsNull();
    }

    [Test]
    public async Task A_read_of_a_key_that_cannot_be_stored_gives_the_default()
    {
        _store.Set("fisheries", 1, "count", 6);

        await Assert.That(_store.Get("fisheries", 1, "Id", 4)).IsEqualTo(4);
        await Assert.That(_store.Get("fisheries", 1, "two words", 4)).IsEqualTo(4);
        await Assert.That(_store.Get("fisheries", 1, "two words")).IsNull();
    }

    [Test]
    public async Task An_element_not_named_by_its_key_is_refused()
    {
        Assert.Throws<ArgumentException>(() => _store.Set("fisheries", 1, "Rules", new XElement("Other")));

        await Assert.That(_store.ToXml()).IsNull();
    }

    [Test]
    public async Task An_element_a_save_cannot_hold_is_refused_and_leaves_the_rest_saveable()
    {
        _store.Set("fisheries", 1, "Rules", Rules());

        Assert.Throws<ArgumentException>(() => _store.Set("fisheries", 1, "Rules", new XElement("Rules", new XElement("Rule", "a\0b"))));
        Assert.Throws<ArgumentException>(() => _store.Set("fisheries", 1, "Rules", new XElement("Rules", new XAttribute("Name", "\ud800"))));
        Assert.Throws<ArgumentException>(() => _store.Set("fisheries", 1, "Rules", new XElement("Rules", new XAttribute("xmlns", "other"))));

        await Assert.That(XNode.DeepEquals(Reload(_store).Get("fisheries", 1, "Rules"), Rules())).IsTrue();
    }

    [Test]
    public async Task The_store_keeps_its_own_copy_of_an_element()
    {
        XElement rules = Rules();
        _store.Set("fisheries", 1, "Rules", rules);
        rules.RemoveAll();
        _store.Get("fisheries", 1, "Rules")!.RemoveAll();

        await Assert.That(XNode.DeepEquals(_store.Get("fisheries", 1, "Rules"), Rules())).IsTrue();
    }

    [Test]
    public async Task A_scalar_read_of_an_element_gives_the_default()
    {
        _store.Set("fisheries", 1, "Rules", Rules());

        await Assert.That(_store.Get("fisheries", 1, "Rules", "none")).IsEqualTo("none");
    }

    [Test]
    public async Task Setting_a_key_replaces_the_other_kind()
    {
        _store.Set("fisheries", 1, "Rules", 6);
        _store.Set("fisheries", 1, "Rules", Rules());

        await Assert.That(_store.Get("fisheries", 1, "Rules", 4)).IsEqualTo(4);
        await Assert.That(Written(_store)).DoesNotContain("Rules=");

        _store.Set("fisheries", 1, "Rules", 8);

        await Assert.That(_store.Get("fisheries", 1, "Rules")).IsNull();
        await Assert.That(Reload(_store).Get("fisheries", 1, "Rules", 4)).IsEqualTo(8);
    }

    [Test]
    [NotInParallel]
    public async Task Numbers_do_not_depend_on_the_players_language()
    {
        System.Globalization.CultureInfo before = System.Globalization.CultureInfo.CurrentCulture;
        try
        {
            System.Globalization.CultureInfo.CurrentCulture = new("de-DE");
            _store.Set("fisheries", 1, "speed", 1.5f);
            System.Globalization.CultureInfo.CurrentCulture = new("en-GB");

            await Assert.That(Reload(_store).Get("fisheries", 1, "speed", 0f)).IsEqualTo(1.5f);
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentCulture = before;
        }
    }

    [Test]
    public async Task Values_are_separate_per_mod_and_per_thing()
    {
        _store.Set("first", 1, "count", 1);
        _store.Set("second", 1, "count", 2);
        _store.Set("first", 2, "count", 3);

        ModSaveStore loaded = Reload(_store);

        await Assert.That(loaded.Get("first", 1, "count", 0)).IsEqualTo(1);
        await Assert.That(loaded.Get("second", 1, "count", 0)).IsEqualTo(2);
        await Assert.That(loaded.Get("first", 2, "count", 0)).IsEqualTo(3);
        await Assert.That(loaded.Get("second", 2, "count", 0)).IsEqualTo(0);
    }

    [Test]
    public async Task Values_of_a_mod_that_is_not_loaded_are_written_back()
    {
        ModSaveStore loaded = Read("""<TorpediaML Format="2"><Mods><Mod Id="absent"><ThingData Id="7" k="kept"><Rules><Rule Id="a" /></Rules></ThingData></Mod></Mods></TorpediaML>""");
        loaded.Set("present", 7, "k", 1);

        ModSaveStore saved = Reload(loaded);

        await Assert.That(saved.Get("absent", 7, "k", "")).IsEqualTo("kept");
        await Assert.That(saved.Get("absent", 7, "Rules")!.ToString(SaveOptions.DisableFormatting)).IsEqualTo("""<Rules><Rule Id="a" /></Rules>""");
    }

    [Test]
    public async Task A_value_of_another_kind_gives_the_default()
    {
        _store.Set("fisheries", 1, "count", "many");

        await Assert.That(_store.Get("fisheries", 1, "count", 4)).IsEqualTo(4);
    }

    [Test]
    public async Task A_thing_with_no_id_keeps_nothing()
    {
        _store.Set("fisheries", 0, "count", 6);
        _store.Set("fisheries", 0, "Rules", Rules());

        await Assert.That(_store.Get("fisheries", 0, "Rules")).IsNull();
        await Assert.That(_store.Get("fisheries", 0, "count", 4)).IsEqualTo(4);
        await Assert.That(_store.ToXml()).IsNull();
    }

    [Test]
    public async Task Nothing_is_held_when_saves_cannot_carry_the_values()
    {
        ModSaveStore store = new(kept: false);

        store.Set("fisheries", 1, "count", 6);
        store.Set("fisheries", 1, "Rules", Rules());

        await Assert.That(store.ToXml()).IsNull();
        await Assert.That(store.Get("fisheries", 1, "count", 4)).IsEqualTo(4);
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
    public async Task Text_a_save_cannot_hold_is_refused_and_leaves_the_rest_saveable()
    {
        _store.Set("fisheries", 1, "name", "Tank");

        Assert.Throws<ArgumentException>(() => _store.Set("fisheries", 1, "name", "a\0b"));
        Assert.Throws<ArgumentException>(() => _store.Set("fisheries", 1, "a\0b", 1));

        await Assert.That(Reload(_store).Get("fisheries", 1, "name", "")).IsEqualTo("Tank");
    }

    [Test]
    [Arguments("<TorpediaML")]
    [Arguments("""<TorpediaML><Mod Id="m"><Thing Id="x"><Value Key="k">1</Value></Thing></Mod></TorpediaML>""")]
    [Arguments("""<TorpediaML><Mod><Thing Id="1"><Value Key="k">1</Value></Thing></Mod></TorpediaML>""")]
    [Arguments("""<TorpediaML Format="2"><Mods><Mod Id="m"><ThingData Id="x" k="1" /></Mod></Mods></TorpediaML>""")]
    [Arguments("""<TorpediaML Format="2"><Mods><Mod><ThingData Id="1" k="1" /></Mod></Mods></TorpediaML>""")]
    public void A_damaged_entry_is_reported(string xml) => Assert.Throws<Exception>(() => Read(xml));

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
}
