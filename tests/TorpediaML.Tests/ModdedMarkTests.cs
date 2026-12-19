namespace TorpediaML.Tests;

public sealed class ModdedMarkTests
{
    [Test]
    public async Task Line_names_the_version_and_the_code_mods()
    {
        await Assert.That(ModdedMark.Line(new ReleaseVersion(0, 2, 0, null), ["botany", "fisheries"])).IsEqualTo("[TorpediaML] this game is modded: TorpediaML 0.2.0, code mods: botany, fisheries");
        await Assert.That(ModdedMark.Line(new ReleaseVersion(0, 2, 0, null), [])).IsEqualTo("[TorpediaML] this game is modded: TorpediaML 0.2.0, code mods: none");
    }
}