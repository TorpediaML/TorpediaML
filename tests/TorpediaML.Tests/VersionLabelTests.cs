namespace TorpediaML.Tests;

public sealed class VersionLabelTests
{
    [Test]
    public async Task AddTo_puts_the_label_in_front_once()
    {
        string expected = $"TorpediaML {Updater.Current} enabled · v0.1.6061 a0c04714d";

        string? text = VersionLabel.AddTo("v0.1.6061 a0c04714d");

        await Assert.That(text).IsEqualTo(expected);
        await Assert.That(VersionLabel.AddTo(text)).IsSameReferenceAs(text);
    }
}