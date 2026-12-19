using System.Text.Json.Nodes;

namespace TorpediaML.Tests;

public sealed class ModSettingsTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("torpediaml-").FullName;

    private string FilePath => Path.Combine(_folder, "Mods", "mymod.json");

    public void Dispose() => Directory.Delete(_folder, true);

    private ModSettings Open() => new("mymod", "My Mod", FilePath);

    [Test]
    public async Task Declared_settings_have_their_defaults_when_there_is_no_file()
    {
        ModSettings settings = Open();

        await Assert.That(settings.Toggle("on", "On", true).Value).IsTrue();
        await Assert.That(settings.Slider("range", "Range", 400, 100, 1000).Value).IsEqualTo(400);
        await Assert.That(settings.Slider("speed", "Speed", 0.5f, 0f, 1f).Value).IsEqualTo(0.5f);
        await Assert.That(settings.Choice("size", "Size", "Medium", "Small", "Medium", "Large").Value).IsEqualTo("Medium");
        await Assert.That(File.Exists(FilePath)).IsFalse();
    }

    [Test]
    public async Task A_changed_value_is_read_back_by_a_new_instance()
    {
        ModSettings settings = Open();
        settings.Toggle("on", "On", true).Value = false;
        settings.Slider("range", "Range", 400, 100, 1000).Value = 750;
        settings.Slider("speed", "Speed", 0.5f, 0f, 1f).Value = 0.25f;
        settings.Choice("size", "Size", "Medium", "Small", "Medium", "Large").Value = "Large";

        ModSettings again = Open();

        await Assert.That(again.Toggle("on", "On", true).Value).IsFalse();
        await Assert.That(again.Slider("range", "Range", 400, 100, 1000).Value).IsEqualTo(750);
        await Assert.That(again.Slider("speed", "Speed", 0.5f, 0f, 1f).Value).IsEqualTo(0.25f);
        await Assert.That(again.Choice("size", "Size", "Medium", "Small", "Medium", "Large").Value).IsEqualTo("Large");
        await Assert.That(Directory.GetFiles(Path.GetDirectoryName(FilePath)!)).IsEquivalentTo([FilePath], CollectionOrdering.Matching);
    }

    [Test]
    public async Task Setting_the_same_value_writes_nothing()
    {
        ModSettings settings = Open();
        settings.Slider("range", "Range", 400, 100, 1000).Value = 400;

        await Assert.That(File.Exists(FilePath)).IsFalse();
    }

    [Test]
    public async Task A_value_of_the_wrong_kind_or_outside_the_limits_gives_that_setting_its_default()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        File.WriteAllText(FilePath, """{"on":"yes","range":5000,"size":"Huge","speed":0.75}""");

        ModSettings settings = Open();

        await Assert.That(settings.Toggle("on", "On", true).Value).IsTrue();
        await Assert.That(settings.Slider("range", "Range", 400, 100, 1000).Value).IsEqualTo(400);
        await Assert.That(settings.Choice("size", "Size", "Medium", "Small", "Medium", "Large").Value).IsEqualTo("Medium");
        await Assert.That(settings.Slider("speed", "Speed", 0.5f, 0f, 1f).Value).IsEqualTo(0.75f);
    }

    [Test]
    public async Task A_hand_edited_file_with_a_comment_and_a_trailing_comma_is_read()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        File.WriteAllText(FilePath, "{\n  // how far the ping reaches\n  \"range\": 750,\n}");

        await Assert.That(Open().Slider("range", "Range", 400, 100, 1000).Value).IsEqualTo(750);
    }

    [Test]
    [Arguments("{\"range\":")]
    [Arguments("[750]")]
    [Arguments("""{"range":750,"range":800}""")]
    public async Task A_broken_file_gives_the_defaults_and_the_next_save_writes_a_valid_file(string json)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        File.WriteAllText(FilePath, json);

        ModSettings settings = Open();
        ModSetting<int> range = settings.Slider("range", "Range", 400, 100, 1000);
        await Assert.That(range.Value).IsEqualTo(400);
        range.Value = 600;

        await Assert.That((int)JsonNode.Parse(File.ReadAllText(FilePath))!["range"]!).IsEqualTo(600);
    }

    [Test]
    public async Task Keys_no_setting_declares_survive_a_save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        File.WriteAllText(FilePath, """{"old":"kept","range":500}""");

        Open().Slider("range", "Range", 400, 100, 1000).Value = 900;

        JsonNode saved = JsonNode.Parse(File.ReadAllText(FilePath))!;
        await Assert.That((string)saved["old"]!).IsEqualTo("kept");
        await Assert.That((int)saved["range"]!).IsEqualTo(900);
    }

    [Test]
    public async Task Declaring_a_setting_wrongly_throws()
    {
        ModSettings settings = Open();
        settings.Toggle("on", "On", true);

        Assert.Throws<InvalidOperationException>(() => settings.Toggle("on", "Again", true));
        await Assert.That(() => settings.Toggle("", "On", true)).Throws<ArgumentException>();
        await Assert.That(() => settings.Toggle("off", " ", true)).Throws<ArgumentException>();
        Assert.Throws<ArgumentException>(() => settings.Slider("range", "Range", 5, 10, 10));
        Assert.Throws<ArgumentException>(() => settings.Slider("speed", "Speed", 0f, 0f, float.PositiveInfinity));
        Assert.Throws<ArgumentOutOfRangeException>(() => settings.Slider("range", "Range", 11, 0, 10));
        Assert.Throws<ArgumentOutOfRangeException>(() => settings.Slider("speed", "Speed", float.NaN, 0f, 1f));
        Assert.Throws<ArgumentException>(() => settings.Choice("size", "Size", "Small"));
        Assert.Throws<ArgumentOutOfRangeException>(() => settings.Choice("size", "Size", "Huge", "Small", "Large"));
    }

    [Test]
    public async Task Setting_a_value_outside_the_limits_throws()
    {
        ModSettings settings = Open();
        ModSetting<int> range = settings.Slider("range", "Range", 400, 100, 1000);
        ModSetting<string> size = settings.Choice("size", "Size", "Medium", "Small", "Medium");

        Assert.Throws<ArgumentOutOfRangeException>(() => range.Value = 1001);
        Assert.Throws<ArgumentOutOfRangeException>(() => size.Value = "Huge");
        await Assert.That(range.Value).IsEqualTo(400);
    }

    [Test]
    public async Task Changed_runs_once_per_change_and_not_for_the_same_value()
    {
        ModSetting<int> range = Open().Slider("range", "Range", 400, 100, 1000);
        List<int> seen = [];
        range.Changed += seen.Add;

        range.Value = 500;
        range.Value = 500;
        range.Value = 600;

        await Assert.That(seen).IsEquivalentTo([500, 600], CollectionOrdering.Matching);
    }

    [Test]
    public async Task A_throwing_Changed_handler_does_not_escape()
    {
        ModSetting<bool> on = Open().Toggle("on", "On", true);
        on.Changed += _ => throw new InvalidOperationException("broken handler");

        on.Value = false;

        await Assert.That(on.Value).IsFalse();
        await Assert.That(File.Exists(FilePath)).IsTrue();
    }

    [Test]
    public async Task A_held_edit_is_applied_and_written_once_with_one_Changed()
    {
        ModSettings settings = Open();
        ModSetting<int> range = settings.Slider("range", "Range", 400, 100, 1000);
        List<int> seen = [];
        range.Changed += seen.Add;

        range.Hold(600);
        range.Hold(700);

        await Assert.That(settings.HasHeld).IsTrue();
        await Assert.That(range.Value).IsEqualTo(400);
        await Assert.That(range.Shown).IsEqualTo(700);
        await Assert.That(seen).IsEmpty();
        await Assert.That(File.Exists(FilePath)).IsFalse();

        settings.ApplyHeld();

        await Assert.That(settings.HasHeld).IsFalse();
        await Assert.That(range.Value).IsEqualTo(700);
        await Assert.That(seen).IsEquivalentTo([700], CollectionOrdering.Matching);
        await Assert.That((int)JsonNode.Parse(File.ReadAllText(FilePath))!["range"]!).IsEqualTo(700);
    }

    [Test]
    public async Task A_discarded_edit_leaves_the_value_and_the_file()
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

        await Assert.That(settings.HasHeld).IsFalse();
        await Assert.That(range.Value).IsEqualTo(500);
        await Assert.That(range.Shown).IsEqualTo(500);
        await Assert.That(changes).IsEqualTo(0);
        await Assert.That(File.Exists(FilePath)).IsFalse();
    }

    [Test]
    public async Task Holding_the_applied_value_drops_the_hold()
    {
        ModSettings settings = Open();
        ModSetting<bool> on = settings.Toggle("on", "On", true);

        on.Hold(false);
        await Assert.That(on.Held).IsTrue();
        on.Hold(true);

        await Assert.That(on.Held).IsFalse();
        await Assert.That(settings.HasHeld).IsFalse();
    }

    [Test]
    public async Task Holding_a_value_outside_the_limits_throws()
    {
        ModSetting<int> range = Open().Slider("range", "Range", 400, 100, 1000);

        Assert.Throws<ArgumentOutOfRangeException>(() => range.Hold(1001));
        await Assert.That(range.Held).IsFalse();
    }

    [Test]
    public async Task HoldDefaults_holds_each_declared_default_of_that_section_only()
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

        await Assert.That(range.Shown).IsEqualTo(400);
        await Assert.That(size.Shown).IsEqualTo("Medium");
        await Assert.That(range.Value).IsEqualTo(900);
        await Assert.That(other.HasHeld).IsFalse();
        settings.ApplyHeld();
        await Assert.That(range.Value).IsEqualTo(400);
        await Assert.That(Open().Choice("size", "Size", "Medium", "Small", "Medium", "Large").Value).IsEqualTo("Medium");
        await Assert.That(otherOn.Value).IsFalse();
    }
}