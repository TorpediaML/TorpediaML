using TorpediaML.Launcher;

namespace TorpediaML.Tests;

public sealed class StagedUpdateTests : IDisposable
{
    private readonly string _game = Directory.CreateTempSubdirectory("torpediaml-").FullName;

    public void Dispose() => Directory.Delete(_game, true);

    private string Stage => Path.Combine(_game, "TorpediaML", "update");

    [Test]
    public async Task Apply_moves_a_ready_stage_into_place_and_keeps_the_old_launcher_aside()
    {
        Write("TorpediaML.exe", "old exe");
        Write("TorpediaML/TorpediaML.Loader.dll", "old loader");
        Write("TorpediaML/no-update", "kept");
        Write("TorpediaML/update/TorpediaML.exe", "new exe");
        Write("TorpediaML/update/TorpediaML/TorpediaML.Loader.dll", "new loader");
        Write("TorpediaML/update/TorpediaML/NEW.txt", "new file");
        Write("TorpediaML/update/ready", "0.2.0");

        await Assert.That(StagedUpdate.Apply(_game)).IsTrue();

        await Assert.That(Read("TorpediaML.exe")).IsEqualTo("new exe");
        await Assert.That(Read("TorpediaML.exe.old")).IsEqualTo("old exe");
        await Assert.That(Read("TorpediaML/TorpediaML.Loader.dll")).IsEqualTo("new loader");
        await Assert.That(Read("TorpediaML/NEW.txt")).IsEqualTo("new file");
        await Assert.That(Read("TorpediaML/no-update")).IsEqualTo("kept");
        await Assert.That(Directory.Exists(Stage)).IsFalse();
        await Assert.That(File.Exists(Path.Combine(_game, "ready"))).IsFalse();
    }

    [Test]
    public async Task Apply_deletes_a_stage_without_the_ready_marker()
    {
        Write("TorpediaML/TorpediaML.Loader.dll", "old loader");
        Write("TorpediaML/update/TorpediaML/TorpediaML.Loader.dll", "half downloaded");

        await Assert.That(StagedUpdate.Apply(_game)).IsFalse();

        await Assert.That(Read("TorpediaML/TorpediaML.Loader.dll")).IsEqualTo("old loader");
        await Assert.That(Directory.Exists(Stage)).IsFalse();
    }

    [Test]
    public async Task Apply_deletes_the_launcher_left_by_the_last_update()
    {
        Write("TorpediaML.exe", "exe");
        Write("TorpediaML.exe.old", "old exe");

        await Assert.That(StagedUpdate.Apply(_game)).IsFalse();

        await Assert.That(File.Exists(Path.Combine(_game, "TorpediaML.exe.old"))).IsFalse();
        await Assert.That(Read("TorpediaML.exe")).IsEqualTo("exe");
    }

    private void Write(string path, string content)
    {
        string file = Path.Combine(_game, path);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, content);
    }

    private string Read(string path) => File.ReadAllText(Path.Combine(_game, path));
}