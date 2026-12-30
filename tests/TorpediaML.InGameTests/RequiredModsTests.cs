using TUnit.Assertions.Enums;

namespace TorpediaML.InGameTests;

[RequiresGame]
[NotInParallel]
[ClassDataSource<GameSession>(Shared = SharedType.PerTestSession)]
public sealed class RequiredModsTests(GameSession game)
{
    private const string _closed = "TorpediaML test: mod update popup closed: (.*)";

    [Test]
    public async Task A_chain_of_required_mods_is_installed_enabled_and_listed_before_the_mods_that_require_them()
    {
        int from = game.Mark();
        await game.Restart(
            () =>
            {
                GameSession.Install("rm-garden", "1.0.0", requires: "rm-soil >= 0.2.0");
                GameSession.Index(("rm-soil", "0.2.0", "rm-water"), ("rm-water", "0.1.0", null));
                game.List(("rm-garden", true));
            },
            popup: "accept");
        string rows = (await game.WaitFor(_closed, from, 60)).Groups[1].Value;

        await game.Restart();

        await Assert.That(rows).IsEqualTo("rm-soil Ready, rm-water Ready");
        await Assert.That(File.Exists(Path.Combine(GameSession.ModFolder("rm-soil"), "mod.toml"))).IsTrue();
        await Assert.That(File.Exists(Path.Combine(GameSession.ModFolder("rm-water"), "mod.toml"))).IsTrue();
        await Assert.That(GameSession.Listed().Where(mod => mod.Id.StartsWith("rm-", StringComparison.Ordinal)))
            .IsEquivalentTo([("rm-water", true), ("rm-soil", true), ("rm-garden", true)], CollectionOrdering.Matching);
    }

    [Test]
    public async Task Declining_a_required_mod_disables_the_mod_that_requires_it()
    {
        int from = game.Mark();
        await game.Restart(
            () =>
            {
                GameSession.Install("rm-garden", "1.0.0", requires: "rm-soil >= 0.2.0");
                GameSession.Index(("rm-soil", "0.2.0", null));
                game.List(("rm-garden", true));
            },
            popup: "decline");
        await game.WaitFor(_closed, from, 60);

        await Assert.That(GameSession.Listed()).Contains(("rm-garden", false));
        await Assert.That(Directory.Exists(GameSession.ModFolder("rm-soil"))).IsFalse();
    }

    [Test]
    public async Task A_required_mod_that_is_disabled_is_enabled_and_moved_before_the_mod_that_requires_it()
    {
        int from = game.Mark();
        await game.Restart(
            () =>
            {
                GameSession.Install("rm-garden", "1.0.0", requires: "rm-soil >= 0.1.0");
                GameSession.Install("rm-soil", "0.1.0");
                GameSession.Index();
                game.List(("rm-garden", true), ("rm-soil", false));
            },
            popup: "accept");
        string rows = (await game.WaitFor(_closed, from, 60)).Groups[1].Value;
        List<(string Id, bool Enabled)> atClose = GameSession.Listed();

        await game.Restart();

        await Assert.That(rows).IsEqualTo("rm-soil Ready");
        (string, bool)[] expected = [("rm-soil", true), ("rm-garden", true)];
        await Assert.That(atClose.Where(mod => mod.Id.StartsWith("rm-", StringComparison.Ordinal)))
            .IsEquivalentTo(expected, CollectionOrdering.Matching);
        // The game reads and writes its mod list again at the next start, and keeps what TorpediaML wrote.
        await Assert.That(GameSession.Listed().Where(mod => mod.Id.StartsWith("rm-", StringComparison.Ordinal)))
            .IsEquivalentTo(expected, CollectionOrdering.Matching);
    }

    [Test]
    public async Task A_required_mod_at_a_version_outside_the_range_is_replaced_by_one_that_fits()
    {
        int from = game.Mark();
        await game.Restart(
            () =>
            {
                GameSession.Install("rm-soil", "0.1.0", index: true);
                GameSession.Install("rm-garden", "1.0.0", requires: "rm-soil >= 0.2.0");
                GameSession.Index(("rm-soil", "0.2.0", null));
                game.List(("rm-soil", true), ("rm-garden", true));
            },
            popup: "accept");
        string rows = (await game.WaitFor(_closed, from, 60)).Groups[1].Value;

        await game.Restart();

        await Assert.That(rows).IsEqualTo("rm-soil Ready");
        await Assert.That(File.ReadAllText(Path.Combine(GameSession.ModFolder("rm-soil"), "mod.toml"))).Contains("version = \"0.2.0\"");
        await Assert.That(GameSession.Listed()).Contains(("rm-garden", true));
    }
}
