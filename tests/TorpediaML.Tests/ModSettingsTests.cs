using System.Text.Json.Nodes;

namespace TorpediaML.Tests;

public sealed class ModSettingsTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("torpediaml-").FullName;

    private string FilePath => Path.Combine(_folder, "Mods", "mymod.json");

    public void Dispose() => Directory.Delete(_folder, true);

    private ModSettings Open() => new("mymod", "My Mod", FilePath);

    [Fact]
    public void Declared_settings_have_their_defaults_when_there_is_no_file()
    {
        ModSettings settings = Open();

        Assert.True(settings.Toggle("on", "On", true).Value);
        Assert.Equal(400, settings.Slider("range", "Range", 400, 100, 1000).Value);
        Assert.Equal(0.5f, settings.Slider("speed", "Speed", 0.5f, 0f, 1f).Value);
        Assert.Equal("Medium", settings.Choice("size", "Size", "Medium", "Small", "Medium", "Large").Value);
        Assert.False(File.Exists(FilePath));
    }

    [Fact]
    public void A_changed_value_is_read_back_by_a_new_instance()
    {
        ModSettings settings = Open();
        settings.Toggle("on", "On", true).Value = false;
        settings.Slider("range", "Range", 400, 100, 1000).Value = 750;
        settings.Slider("speed", "Speed", 0.5f, 0f, 1f).Value = 0.25f;
        settings.Choice("size", "Size", "Medium", "Small", "Medium", "Large").Value = "Large";

        ModSettings again = Open();

        Assert.False(again.Toggle("on", "On", true).Value);
        Assert.Equal(750, again.Slider("range", "Range", 400, 100, 1000).Value);
        Assert.Equal(0.25f, again.Slider("speed", "Speed", 0.5f, 0f, 1f).Value);
        Assert.Equal("Large", again.Choice("size", "Size", "Medium", "Small", "Medium", "Large").Value);
        Assert.Equal([FilePath], Directory.GetFiles(Path.GetDirectoryName(FilePath)!));
    }

    [Fact]
    public void Setting_the_same_value_writes_nothing()
    {
        ModSettings settings = Open();
        settings.Slider("range", "Range", 400, 100, 1000).Value = 400;

        Assert.False(File.Exists(FilePath));
    }

    [Fact]
    public void A_value_of_the_wrong_kind_or_outside_the_limits_gives_that_setting_its_default()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        File.WriteAllText(FilePath, """{"on":"yes","range":5000,"size":"Huge","speed":0.75}""");

        ModSettings settings = Open();

        Assert.True(settings.Toggle("on", "On", true).Value);
        Assert.Equal(400, settings.Slider("range", "Range", 400, 100, 1000).Value);
        Assert.Equal("Medium", settings.Choice("size", "Size", "Medium", "Small", "Medium", "Large").Value);
        Assert.Equal(0.75f, settings.Slider("speed", "Speed", 0.5f, 0f, 1f).Value);
    }

    [Fact]
    public void A_hand_edited_file_with_a_comment_and_a_trailing_comma_is_read()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        File.WriteAllText(FilePath, "{\n  // how far the ping reaches\n  \"range\": 750,\n}");

        Assert.Equal(750, Open().Slider("range", "Range", 400, 100, 1000).Value);
    }

    [Theory]
    [InlineData("{\"range\":")]
    [InlineData("[750]")]
    [InlineData("""{"range":750,"range":800}""")]
    public void A_broken_file_gives_the_defaults_and_the_next_save_writes_a_valid_file(string json)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        File.WriteAllText(FilePath, json);

        ModSettings settings = Open();
        ModSetting<int> range = settings.Slider("range", "Range", 400, 100, 1000);
        Assert.Equal(400, range.Value);
        range.Value = 600;

        Assert.Equal(600, (int)JsonNode.Parse(File.ReadAllText(FilePath))!["range"]!);
    }

    [Fact]
    public void Keys_no_setting_declares_survive_a_save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        File.WriteAllText(FilePath, """{"old":"kept","range":500}""");

        Open().Slider("range", "Range", 400, 100, 1000).Value = 900;

        JsonNode saved = JsonNode.Parse(File.ReadAllText(FilePath))!;
        Assert.Equal("kept", (string)saved["old"]!);
        Assert.Equal(900, (int)saved["range"]!);
    }

    [Fact]
    public void Declaring_a_setting_wrongly_throws()
    {
        ModSettings settings = Open();
        settings.Toggle("on", "On", true);

        Assert.Throws<InvalidOperationException>(() => settings.Toggle("on", "Again", true));
        Assert.ThrowsAny<ArgumentException>(() => settings.Toggle("", "On", true));
        Assert.ThrowsAny<ArgumentException>(() => settings.Toggle("off", " ", true));
        Assert.Throws<ArgumentException>(() => settings.Slider("range", "Range", 5, 10, 10));
        Assert.Throws<ArgumentException>(() => settings.Slider("speed", "Speed", 0f, 0f, float.PositiveInfinity));
        Assert.Throws<ArgumentOutOfRangeException>(() => settings.Slider("range", "Range", 11, 0, 10));
        Assert.Throws<ArgumentOutOfRangeException>(() => settings.Slider("speed", "Speed", float.NaN, 0f, 1f));
        Assert.Throws<ArgumentException>(() => settings.Choice("size", "Size", "Small"));
        Assert.Throws<ArgumentOutOfRangeException>(() => settings.Choice("size", "Size", "Huge", "Small", "Large"));
    }

    [Fact]
    public void Setting_a_value_outside_the_limits_throws()
    {
        ModSettings settings = Open();
        ModSetting<int> range = settings.Slider("range", "Range", 400, 100, 1000);
        ModSetting<string> size = settings.Choice("size", "Size", "Medium", "Small", "Medium");

        Assert.Throws<ArgumentOutOfRangeException>(() => range.Value = 1001);
        Assert.Throws<ArgumentOutOfRangeException>(() => size.Value = "Huge");
        Assert.Equal(400, range.Value);
    }

    [Fact]
    public void Changed_runs_once_per_change_and_not_for_the_same_value()
    {
        ModSetting<int> range = Open().Slider("range", "Range", 400, 100, 1000);
        List<int> seen = [];
        range.Changed += seen.Add;

        range.Value = 500;
        range.Value = 500;
        range.Value = 600;

        Assert.Equal([500, 600], seen);
    }

    [Fact]
    public void A_throwing_Changed_handler_does_not_escape()
    {
        ModSetting<bool> on = Open().Toggle("on", "On", true);
        on.Changed += _ => throw new InvalidOperationException("broken handler");

        on.Value = false;

        Assert.False(on.Value);
        Assert.True(File.Exists(FilePath));
    }

    [Fact]
    public void A_held_edit_is_applied_and_written_once_with_one_Changed()
    {
        ModSettings settings = Open();
        ModSetting<int> range = settings.Slider("range", "Range", 400, 100, 1000);
        List<int> seen = [];
        range.Changed += seen.Add;

        range.Hold(600);
        range.Hold(700);

        Assert.True(settings.HasHeld);
        Assert.Equal(400, range.Value);
        Assert.Equal(700, range.Shown);
        Assert.Empty(seen);
        Assert.False(File.Exists(FilePath));

        settings.ApplyHeld();

        Assert.False(settings.HasHeld);
        Assert.Equal(700, range.Value);
        Assert.Equal([700], seen);
        Assert.Equal(700, (int)JsonNode.Parse(File.ReadAllText(FilePath))!["range"]!);
    }

    [Fact]
    public void A_discarded_edit_leaves_the_value_and_the_file()
    {
        ModSettings settings = Open();
        ModSetting<int> range = settings.Slider("range", "Range", 400, 100, 1000);
        range.Value = 500;
        // Removed so any write shows.
        File.Delete(FilePath);
        int changes = 0;
        range.Changed += _ => changes++;

        range.Hold(800);
        settings.DiscardHeld();
        settings.ApplyHeld();

        Assert.False(settings.HasHeld);
        Assert.Equal(500, range.Value);
        Assert.Equal(500, range.Shown);
        Assert.Equal(0, changes);
        Assert.False(File.Exists(FilePath));
    }

    [Fact]
    public void Holding_the_applied_value_drops_the_hold()
    {
        ModSettings settings = Open();
        ModSetting<bool> on = settings.Toggle("on", "On", true);

        on.Hold(false);
        Assert.True(on.Held);
        on.Hold(true);

        Assert.False(on.Held);
        Assert.False(settings.HasHeld);
    }

    [Fact]
    public void Holding_a_value_outside_the_limits_throws()
    {
        ModSetting<int> range = Open().Slider("range", "Range", 400, 100, 1000);

        Assert.Throws<ArgumentOutOfRangeException>(() => range.Hold(1001));
        Assert.False(range.Held);
    }

    [Fact]
    public void HoldDefaults_holds_each_declared_default_of_that_section_only()
    {
        ModSettings settings = Open();
        ModSetting<int> range = settings.Slider("range", "Range", 400, 100, 1000);
        ModSetting<string> size = settings.Choice("size", "Size", "Medium", "Small", "Medium", "Large");
        range.Value = 900;
        size.Value = "Large";
        ModSettings other = new("other", "Other", Path.Combine(_folder, "Mods", "other.json"));
        ModSetting<bool> otherOn = other.Toggle("on", "On", true);
        otherOn.Value = false;

        settings.HoldDefaults();

        Assert.Equal(400, range.Shown);
        Assert.Equal("Medium", size.Shown);
        Assert.Equal(900, range.Value);
        Assert.False(other.HasHeld);
        settings.ApplyHeld();
        Assert.Equal(400, range.Value);
        Assert.Equal("Medium", Open().Choice("size", "Size", "Medium", "Small", "Medium", "Large").Value);
        Assert.False(otherOn.Value);
    }
}
