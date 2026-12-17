namespace TorpediaML.Tests;

public sealed class ModdedMarkTests
{
    [Fact]
    public void Line_names_the_version_and_the_code_mods()
    {
        Assert.Equal(
            "[TorpediaML] this game is modded: TorpediaML 0.2.0, code mods: botany, fisheries",
            ModdedMark.Line(new Version(0, 2, 0, 0), ["botany", "fisheries"]));
        Assert.Equal(
            "[TorpediaML] this game is modded: TorpediaML 0.2.0, code mods: none",
            ModdedMark.Line(new Version(0, 2, 0, 0), []));
    }
}
