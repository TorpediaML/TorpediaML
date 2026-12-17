using TorpediaML.Launcher;

namespace TorpediaML.Tests;

public sealed class StagedUpdateTests : IDisposable
{
    private readonly string _game = Directory.CreateTempSubdirectory("torpediaml-").FullName;

    public void Dispose() => Directory.Delete(_game, true);

    private string Stage => Path.Combine(_game, "TorpediaML", "update");

    [Fact]
    public void Apply_moves_a_ready_stage_into_place_and_keeps_the_old_launcher_aside()
    {
        Write("TorpediaML.exe", "old exe");
        Write("TorpediaML/TorpediaML.Loader.dll", "old loader");
        Write("TorpediaML/no-update", "kept");
        Write("TorpediaML/update/TorpediaML.exe", "new exe");
        Write("TorpediaML/update/TorpediaML/TorpediaML.Loader.dll", "new loader");
        Write("TorpediaML/update/TorpediaML/NEW.txt", "new file");
        Write("TorpediaML/update/ready", "0.2.0");

        Assert.True(StagedUpdate.Apply(_game));

        Assert.Equal("new exe", Read("TorpediaML.exe"));
        Assert.Equal("old exe", Read("TorpediaML.exe.old"));
        Assert.Equal("new loader", Read("TorpediaML/TorpediaML.Loader.dll"));
        Assert.Equal("new file", Read("TorpediaML/NEW.txt"));
        Assert.Equal("kept", Read("TorpediaML/no-update"));
        Assert.False(Directory.Exists(Stage));
        Assert.False(File.Exists(Path.Combine(_game, "ready")));
    }

    [Fact]
    public void Apply_deletes_a_stage_without_the_ready_marker()
    {
        Write("TorpediaML/TorpediaML.Loader.dll", "old loader");
        Write("TorpediaML/update/TorpediaML/TorpediaML.Loader.dll", "half downloaded");

        Assert.False(StagedUpdate.Apply(_game));

        Assert.Equal("old loader", Read("TorpediaML/TorpediaML.Loader.dll"));
        Assert.False(Directory.Exists(Stage));
    }

    [Fact]
    public void Apply_deletes_the_launcher_left_by_the_last_update()
    {
        Write("TorpediaML.exe", "exe");
        Write("TorpediaML.exe.old", "old exe");

        Assert.False(StagedUpdate.Apply(_game));

        Assert.False(File.Exists(Path.Combine(_game, "TorpediaML.exe.old")));
        Assert.Equal("exe", Read("TorpediaML.exe"));
    }

    private void Write(string path, string content)
    {
        string file = Path.Combine(_game, path);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, content);
    }

    private string Read(string path) => File.ReadAllText(Path.Combine(_game, path));
}
