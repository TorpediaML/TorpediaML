using TorpediaML.Launcher;

namespace TorpediaML.Tests;

public sealed class GameLocatorTests : IDisposable
{
    private readonly string _games = Directory.CreateTempSubdirectory("torpediaml-").FullName;

    public void Dispose() => Directory.Delete(_games, true);

    private string Install => Path.Combine(_games, "TorpediaML");

    [Fact]
    public void Find_prefers_the_game_next_to_the_launcher_over_the_sibling_folder()
    {
        Write("TorpediaML/Torpedia.exe", "game");
        Write("Torpedia/Torpedia.exe", "game");

        Assert.Equal(Install, GameLocator.Find(Install));
    }

    [Fact]
    public void Find_falls_back_to_the_Torpedia_folder_beside_the_install()
    {
        Directory.CreateDirectory(Install);

        Assert.Equal(Path.Combine(_games, "Torpedia"), GameLocator.Find(Install + Path.DirectorySeparatorChar));
    }

    private void Write(string path, string content)
    {
        string file = Path.Combine(_games, path);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, content);
    }
}
