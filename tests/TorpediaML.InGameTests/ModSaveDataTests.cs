using System.IO.Compression;

namespace TorpediaML.InGameTests;

[RequiresGame]
[NotInParallel]
[ClassDataSource<GameSession>(Shared = SharedType.PerTestSession)]
public sealed class ModSaveDataTests(GameSession game)
{
    private static string[] Entries()
    {
        string save = Path.Combine(GameSession.WorldFolder, "world.save");
        using ZipArchive zip = ZipFile.OpenRead(save);
        return [.. zip.Entries.Select(entry => entry.FullName)];
    }

    private Task<string> FirstDevice() => First("device");

    private async Task<string> First(string kind) => (await game.Ask($"savedatafirst {kind}", $@"{kind} (\d+)")).Groups[1].Value;

    private async Task<string> What(string thing) => (await game.Ask($"savedatawhat {thing}", $"{thing} is (.+)")).Groups[1].Value;

    private Task Set(string thing, int value) => game.Ask($"savedataset {thing} {value}", $"set {thing} to {value}");

    private async Task<string> Get(string thing) => (await game.Ask($"savedataget {thing}", $@"{thing} holds (-?\d+)")).Groups[1].Value;

    [Test]
    public async Task Loading_brings_back_the_value_that_was_saved()
    {
        await game.NewGame();
        string device = await FirstDevice();
        await Set(device, 6);
        await game.Save();
        await Set(device, 9);

        await game.Load();

        await Assert.That(await Get(device)).IsEqualTo("6");
    }

    [Test]
    [Arguments("device")]
    [Arguments("item")]
    [Arguments("crew")]
    public async Task The_value_comes_back_on_the_same_thing(string kind)
    {
        await game.NewGame();
        string thing = await First(kind);
        string what = await What(thing);
        await Set(thing, 6);
        await game.Save();

        await game.Load();

        await Assert.That(await What(thing)).IsEqualTo(what);
        await Assert.That(await Get(thing)).IsEqualTo("6");
    }

    [Test]
    public async Task A_thing_can_read_its_value_while_the_save_loads()
    {
        await game.NewGame();
        string device = await FirstDevice();
        await Set(device, 6);
        await game.Save();
        await Set(device, 9);
        int from = game.Mark();

        await game.Load();

        await game.WaitFor($"{device} loading with 6", from, 1);
    }

    [Test]
    public async Task The_values_are_still_there_after_the_game_is_restarted()
    {
        await game.NewGame();
        string device = await FirstDevice();
        await Set(device, 6);
        await game.Save();

        await game.Restart();
        await game.Load();

        await Assert.That(await Get(device)).IsEqualTo("6");
    }

    [Test]
    public async Task A_nested_element_is_still_there_after_the_game_is_restarted()
    {
        await game.NewGame();
        string device = await FirstDevice();
        await game.Ask($"savedatasetrules {device} 40", $"set rules of {device}");
        await game.Save();

        await game.Restart();
        await game.Load();

        string rules = (await game.Ask($"savedatarules {device}", $"{device} rules (.+)")).Groups[1].Value;
        await Assert.That(rules).IsEqualTo("""<Rules><Rule Id="a"><When Above="40" /></Rule></Rules>""");
    }

    [Test]
    public async Task A_timed_autosave_has_the_values_of_its_moment()
    {
        await game.NewGame();
        string device = await FirstDevice();
        await Set(device, 6);
        await game.Save();
        await Set(device, 8);
        await game.WaitForAutosave();
        await Set(device, 9);

        await game.Load("newest");

        await Assert.That(await Get(device)).IsEqualTo("8");
    }

    [Test]
    public async Task A_new_game_starts_with_no_values()
    {
        await game.NewGame();
        string device = await FirstDevice();
        await Set(device, 6);

        await game.NewGame();

        // The same scenario gives its first device the same id, so a value left over would show.
        await Assert.That(await FirstDevice()).IsEqualTo(device);
        await Assert.That(await Get(device)).IsEqualTo("-1");
    }

    [Test]
    public async Task A_save_with_no_values_has_no_entry_and_loads_with_none()
    {
        await game.NewGame();
        string device = await FirstDevice();
        await game.Save();
        await Assert.That(Entries()).DoesNotContain("TorpediaML.GridBase.xml");
        await Set(device, 6);

        await game.Load();

        await Assert.That(await Get(device)).IsEqualTo("-1");
    }

    [Test]
    public async Task The_games_save_check_keeps_the_values()
    {
        await game.NewGame();
        string device = await FirstDevice();
        await Set(device, 6);

        await game.Ask("savecheck", "savecheck: .*(loaded back|differences)", 60);

        await Assert.That(await Get(device)).IsEqualTo("6");
    }

    // The runtime recompiles a method after about 30 calls, so the patched save code is replaced along the way.
    [Test]
    public async Task The_fortieth_save_of_a_session_still_has_the_values()
    {
        await game.NewGame();
        string device = await FirstDevice();
        for (int i = 1; i <= 40; i++)
        {
            await Set(device, i);
            await game.Save();
        }
        await Assert.That(Entries()).Contains("TorpediaML.GridBase.xml");

        await game.Load();

        await Assert.That(await Get(device)).IsEqualTo("40");
    }
}
