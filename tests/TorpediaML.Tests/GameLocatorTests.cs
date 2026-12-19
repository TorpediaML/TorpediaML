using TorpediaML.Launcher;

namespace TorpediaML.Tests;

public sealed class GameLocatorTests : IDisposable
{
    private readonly string _games = Directory.CreateTempSubdirectory("torpediaml-").FullName;

    public void Dispose() => Directory.Delete(_games, true);

    private string Install => Path.Combine(_games, "TorpediaML");

    [Test]
    public async Task Find_prefers_the_game_next_to_the_launcher_over_the_sibling_folder()
    {
        Write("TorpediaML/Torpedia.exe", "game");
        Write("Torpedia/Torpedia.exe", "game");

        await Assert.That(GameLocator.Find(Install)).IsEqualTo(Install);
    }

    [Test]
    public async Task Find_falls_back_to_the_Torpedia_folder_beside_the_install()
    {
        Directory.CreateDirectory(Install);

        await Assert.That(GameLocator.Find(Install + Path.DirectorySeparatorChar)).IsEqualTo(Path.Combine(_games, "Torpedia"));
    }

    private void Write(string path, string content)
    {
        string file = Path.Combine(_games, path);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, content);
    }
}