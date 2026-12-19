namespace TorpediaML.Tests;

// SettingsManager is static, so its tests cannot share it with each other.
[NotInParallel]
public sealed class SettingsManagerTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("torpediaml-").FullName;

    private string Root => Path.Combine(_folder, "Config", "TorpediaML");

    private string Legacy => Path.Combine(_folder, "TorpediaML");

    public SettingsManagerTests() => Directory.CreateDirectory(Legacy);

    public void Dispose() => Directory.Delete(_folder, true);

    [Test]
    public async Task The_root_is_Config_TorpediaML_beside_the_Mods_folder()
    {
        await Assert.That(SettingsManager.RootFor(Path.Combine(_folder, "Mods"))).IsEqualTo(Root);
        await Assert.That(SettingsManager.RootFor(Path.Combine(_folder, "Mods") + Path.DirectorySeparatorChar)).IsEqualTo(Root);
    }

    [Test]
    public async Task Each_mod_gets_its_own_file()
    {
        SettingsManager.Start(Root, Legacy);

        SettingsManager.For("first", "First").Toggle("on", "On", true).Value = false;
        SettingsManager.For("second", "Second").Toggle("on", "On", true).Value = false;

        await Assert.That(Directory.GetFiles(Path.Combine(Root, "Mods")).Order()).IsEquivalentTo([Path.Combine(Root, "Mods", "first.json"), Path.Combine(Root, "Mods", "second.json")], CollectionOrdering.Matching);
    }

    [Test]
    [Arguments("ab")]
    [Arguments("1mod")]
    [Arguments("MyMod")]
    [Arguments("my/mod")]
    [Arguments("mod\n")]
    public void A_mod_id_outside_the_game_rule_is_rejected(string modId)
    {
        SettingsManager.Start(Root, Legacy);

        Assert.Throws<ArgumentException>(() => SettingsManager.For(modId, "Name"));
    }

    [Test]
    [Arguments("con")]
    [Arguments("nul")]
    [Arguments("com1")]
    [Arguments("lpt9")]
    [Arguments("nul.pack")]
    [Arguments("mymod.")]
    public async Task A_mod_id_Windows_cannot_use_as_a_file_name_is_rejected(string modId)
    {
        SettingsManager.Start(Root, Legacy);

        ArgumentException e = Assert.Throws<ArgumentException>(() => SettingsManager.For(modId, "Name"));
        await Assert.That(e.Message).Contains("Windows");
    }

    [Test]
    [Arguments("console")]
    [Arguments("com10")]
    [Arguments("auxiliary")]
    [Arguments("con-mod")]
    public void A_mod_id_that_only_starts_like_a_device_name_is_accepted(string modId)
    {
        SettingsManager.Start(Root, Legacy);

        SettingsManager.For(modId, "Name");
    }

    [Test]
    public async Task No_update_turns_the_check_off_and_is_deleted()
    {
        File.WriteAllText(Path.Combine(Legacy, "no-update"), "");

        SettingsManager.Start(Root, Legacy);

        await Assert.That(SettingsManager.CheckForUpdates.Value).IsFalse();
        await Assert.That(SettingsManager.CheckForModUpdates.Value).IsFalse();
        await Assert.That(SettingsManager.Sections[0].Visible).IsEquivalentTo<IList<IHeldSetting>, IHeldSetting>([SettingsManager.CheckForUpdates, SettingsManager.CheckForModUpdates, SettingsManager.PreviewUpdates, SettingsManager.PreviewModUpdates, SettingsManager.UpdateWait], CollectionOrdering.Matching);
        await Assert.That(File.Exists(Path.Combine(Legacy, "no-update"))).IsFalse();
        SettingsManager.Start(Root, Legacy);
        await Assert.That(SettingsManager.CheckForUpdates.Value).IsFalse();
        await Assert.That(SettingsManager.CheckForModUpdates.Value).IsFalse();
    }

    [Test]
    public async Task The_mod_update_check_defaults_to_the_TorpediaML_update_check()
    {
        Directory.CreateDirectory(Root);
        File.WriteAllText(Path.Combine(Root, "TorpediaML.json"), """{ "check-updates": false }""");

        SettingsManager.Start(Root, Legacy);

        await Assert.That(SettingsManager.CheckForModUpdates.Value).IsFalse();
    }

    [Test]
    public async Task No_update_is_kept_when_the_settings_cannot_be_written()
    {
        File.WriteAllText(Path.Combine(Legacy, "no-update"), "");
        string blocked = Path.Combine(_folder, "blocked");
        File.WriteAllText(blocked, "");

        SettingsManager.Start(blocked, Legacy);

        await Assert.That(SettingsManager.CheckForUpdates.Value).IsFalse();
        await Assert.That(File.Exists(Path.Combine(Legacy, "no-update"))).IsTrue();
    }

    [Test]
    public async Task Skipped_version_is_carried_over_and_deleted()
    {
        File.WriteAllText(Path.Combine(Legacy, "skipped-version"), "0.6.0\n");

        SettingsManager.Start(Root, Legacy);

        await Assert.That(SettingsManager.SkippedVersion.Value).IsEqualTo("0.6.0");
        await Assert.That(File.Exists(Path.Combine(Legacy, "skipped-version"))).IsFalse();
        SettingsManager.Start(Root, Legacy);
        await Assert.That(SettingsManager.SkippedVersion.Value).IsEqualTo("0.6.0");
    }

    [Test]
    public async Task A_skipped_version_that_is_not_a_version_is_ignored()
    {
        File.WriteAllText(Path.Combine(Legacy, "skipped-version"), "v0.6.0");

        SettingsManager.Start(Root, Legacy);

        await Assert.That(SettingsManager.SkippedVersion.Value).IsEqualTo("");
        await Assert.That(File.Exists(Path.Combine(Root, "TorpediaML.json"))).IsFalse();
    }

    [Test]
    public async Task Held_edits_of_every_section_are_applied_or_discarded_together()
    {
        SettingsManager.Start(Root, Legacy);
        ModSetting<int> range = SettingsManager.For("first", "First").Slider("range", "Range", 400, 100, 1000);
        await Assert.That(SettingsManager.HasHeld).IsFalse();

        SettingsManager.CheckForUpdates.Hold(false);
        range.Hold(600);
        await Assert.That(SettingsManager.HasHeld).IsTrue();
        SettingsManager.DiscardHeld();

        await Assert.That(SettingsManager.HasHeld).IsFalse();
        await Assert.That(SettingsManager.CheckForUpdates.Value).IsTrue();
        await Assert.That(range.Value).IsEqualTo(400);
        await Assert.That(Directory.Exists(Root)).IsFalse();

        SettingsManager.CheckForUpdates.Hold(false);
        range.Hold(600);
        SettingsManager.ApplyHeld();

        await Assert.That(SettingsManager.HasHeld).IsFalse();
        await Assert.That(SettingsManager.CheckForUpdates.Value).IsFalse();
        await Assert.That(range.Value).IsEqualTo(600);
        await Assert.That(File.Exists(Path.Combine(Root, "TorpediaML.json"))).IsTrue();
        await Assert.That(File.Exists(Path.Combine(Root, "Mods", "first.json"))).IsTrue();
    }

    [Test]
    public async Task Without_old_files_nothing_changes()
    {
        SettingsManager.Start(Root, Legacy);

        await Assert.That(SettingsManager.CheckForUpdates.Value).IsTrue();
        await Assert.That(SettingsManager.CheckForModUpdates.Value).IsTrue();
        await Assert.That(SettingsManager.PreviewUpdates.Value).IsFalse();
        await Assert.That(SettingsManager.PreviewModUpdates.Value).IsFalse();
        await Assert.That(SettingsManager.SkippedVersion.Value).IsEqualTo("");
        await Assert.That(Directory.Exists(Root)).IsFalse();
    }
}