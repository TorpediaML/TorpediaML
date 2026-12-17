namespace TorpediaML.Tests;

public sealed class VersionLabelTests
{
    [Fact]
    public void AddTo_puts_the_label_in_front_once()
    {
        string expected = $"TorpediaML {Updater.Current.ToString(3)} enabled · v0.1.6061 a0c04714d";

        string? text = VersionLabel.AddTo("v0.1.6061 a0c04714d");

        Assert.Equal(expected, text);
        Assert.Same(text, VersionLabel.AddTo(text));
    }
}
