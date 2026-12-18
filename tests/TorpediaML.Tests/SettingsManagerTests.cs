namespace TorpediaML.Tests;

public sealed class SettingsManagerTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("torpediaml-").FullName;

    private string Root => Path.Combine(_folder, "Config", "TorpediaML");

    private string Legacy => Path.Combine(_folder, "TorpediaML");

    public SettingsManagerTests() => Directory.CreateDirectory(Legacy);

    public void Dispose() => Directory.Delete(_folder, true);

    [Fact]
    public void The_root_is_Config_TorpediaML_beside_the_Mods_folder()
    {
        Assert.Equal(Root, SettingsManager.RootFor(Path.Combine(_folder, "Mods")));
        Assert.Equal(Root, SettingsManager.RootFor(Path.Combine(_folder, "Mods") + Path.DirectorySeparatorChar));
    }

    [Fact]
    public void Each_mod_gets_its_own_file()
    {
        SettingsManager.Start(Root, Legacy);

        SettingsManager.For("first", "First").Toggle("on", "On", true).Value = false;
        SettingsManager.For("second", "Second").Toggle("on", "On", true).Value = false;

        Assert.Equal(
            [Path.Combine(Root, "Mods", "first.json"), Path.Combine(Root, "Mods", "second.json")],
            Directory.GetFiles(Path.Combine(Root, "Mods")).Order());
    }

    [Theory]
    [InlineData("ab")]
    [InlineData("1mod")]
    [InlineData("MyMod")]
    [InlineData("my/mod")]
    [InlineData("mod\n")]
    public void A_mod_id_outside_the_game_rule_is_rejected(string modId)
    {
        SettingsManager.Start(Root, Legacy);

        Assert.Throws<ArgumentException>(() => SettingsManager.For(modId, "Name"));
    }

    [Theory]
    [InlineData("con")]
    [InlineData("nul")]
    [InlineData("com1")]
    [InlineData("lpt9")]
    [InlineData("nul.pack")]
    [InlineData("mymod.")]
    public void A_mod_id_Windows_cannot_use_as_a_file_name_is_rejected(string modId)
    {
        SettingsManager.Start(Root, Legacy);

        ArgumentException e = Assert.Throws<ArgumentException>(() => SettingsManager.For(modId, "Name"));
        Assert.Contains("Windows", e.Message);
    }

    [Theory]
    [InlineData("console")]
    [InlineData("com10")]
    [InlineData("auxiliary")]
    [InlineData("con-mod")]
    public void A_mod_id_that_only_starts_like_a_device_name_is_accepted(string modId)
    {
        SettingsManager.Start(Root, Legacy);

        SettingsManager.For(modId, "Name");
    }

    [Fact]
    public void No_update_turns_the_check_off_and_is_deleted()
    {
        File.WriteAllText(Path.Combine(Legacy, "no-update"), "");

        SettingsManager.Start(Root, Legacy);

        Assert.False(SettingsManager.CheckForUpdates.Value);
        Assert.False(SettingsManager.CheckForModUpdates.Value);
        Assert.Equal([SettingsManager.CheckForUpdates, SettingsManager.CheckForModUpdates], SettingsManager.Sections[0].Visible);
        Assert.False(File.Exists(Path.Combine(Legacy, "no-update")));
        SettingsManager.Start(Root, Legacy);
        Assert.False(SettingsManager.CheckForUpdates.Value);
        Assert.False(SettingsManager.CheckForModUpdates.Value);
    }

    [Fact]
    public void The_mod_update_check_defaults_to_the_TorpediaML_update_check()
    {
        Directory.CreateDirectory(Root);
        File.WriteAllText(Path.Combine(Root, "TorpediaML.json"), """{ "check-updates": false }""");

        SettingsManager.Start(Root, Legacy);

        Assert.False(SettingsManager.CheckForModUpdates.Value);
    }

    [Fact]
    public void No_update_is_kept_when_the_settings_cannot_be_written()
    {
        File.WriteAllText(Path.Combine(Legacy, "no-update"), "");
        string blocked = Path.Combine(_folder, "blocked");
        File.WriteAllText(blocked, "");

        SettingsManager.Start(blocked, Legacy);

        Assert.False(SettingsManager.CheckForUpdates.Value);
        Assert.True(File.Exists(Path.Combine(Legacy, "no-update")));
    }

    [Fact]
    public void Skipped_version_is_carried_over_and_deleted()
    {
        File.WriteAllText(Path.Combine(Legacy, "skipped-version"), "0.6.0\n");

        SettingsManager.Start(Root, Legacy);

        Assert.Equal("0.6.0", SettingsManager.SkippedVersion.Value);
        Assert.False(File.Exists(Path.Combine(Legacy, "skipped-version")));
        SettingsManager.Start(Root, Legacy);
        Assert.Equal("0.6.0", SettingsManager.SkippedVersion.Value);
    }

    [Fact]
    public void A_skipped_version_that_is_not_a_version_is_ignored()
    {
        File.WriteAllText(Path.Combine(Legacy, "skipped-version"), "v0.6.0");

        SettingsManager.Start(Root, Legacy);

        Assert.Equal("", SettingsManager.SkippedVersion.Value);
        Assert.False(File.Exists(Path.Combine(Root, "TorpediaML.json")));
    }

    [Fact]
    public void Held_edits_of_every_section_are_applied_or_discarded_together()
    {
        SettingsManager.Start(Root, Legacy);
        ModSetting<int> range = SettingsManager.For("first", "First").Slider("range", "Range", 400, 100, 1000);
        Assert.False(SettingsManager.HasHeld);

        SettingsManager.CheckForUpdates.Hold(false);
        range.Hold(600);
        Assert.True(SettingsManager.HasHeld);
        SettingsManager.DiscardHeld();

        Assert.False(SettingsManager.HasHeld);
        Assert.True(SettingsManager.CheckForUpdates.Value);
        Assert.Equal(400, range.Value);
        Assert.False(Directory.Exists(Root));

        SettingsManager.CheckForUpdates.Hold(false);
        range.Hold(600);
        SettingsManager.ApplyHeld();

        Assert.False(SettingsManager.HasHeld);
        Assert.False(SettingsManager.CheckForUpdates.Value);
        Assert.Equal(600, range.Value);
        Assert.True(File.Exists(Path.Combine(Root, "TorpediaML.json")));
        Assert.True(File.Exists(Path.Combine(Root, "Mods", "first.json")));
    }

    [Fact]
    public void Without_old_files_nothing_changes()
    {
        SettingsManager.Start(Root, Legacy);

        Assert.True(SettingsManager.CheckForUpdates.Value);
        Assert.True(SettingsManager.CheckForModUpdates.Value);
        Assert.Equal("", SettingsManager.SkippedVersion.Value);
        Assert.False(Directory.Exists(Root));
    }
}
