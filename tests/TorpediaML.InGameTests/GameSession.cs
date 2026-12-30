using System.Text.RegularExpressions;
using TUnit.Core.Interfaces;

namespace TorpediaML.InGameTests;

/// <summary>
/// One run of the game with this build of the loader and only the SaveTest mod, driven through its console. Its output is also kept in
/// run/ingame.log beside the tests.
/// </summary>
public sealed partial class GameSession : IAsyncInitializer, IAsyncDisposable
{
    public const string World = "TorpediaML Save Data Test";

    public static string WorldFolder => Path.Combine(GameDir, "UserData", "Saves", World);

    public async Task InitializeAsync()
    {
        Deploy();
        try
        {
            await Start();
        }
        catch
        {
            await DisposeAsync();
            throw;
        }
    }

    /// <summary>
    /// Closes the game and starts it again.
    /// </summary>
    public async Task Restart()
    {
        await Quit();
        await Start(_standIns);
    }

    /// <summary>
    /// Leaves any game being played and starts a new one, always the same world. The game refuses both commands while a load
    /// is finishing, so they are repeated until they work.
    /// </summary>
    public async Task NewGame()
    {
        int from = Mark();
        for (int tries = 0; tries < 20; tries++)
        {
            await Send("exit");
            await Send("new RagTagCrew 1");
            if (await TryWaitFor("new game '", from, 1) is not null)
            {
                break;
            }
        }
        await WaitFor("arrived at", from, 30);
    }

    /// <summary>
    /// Has the game's autosave timer run out. It counts only while the game is unpaused.
    /// </summary>
    public async Task WaitForAutosave()
    {
        await Ask("autosave on", "autosave on");
        await SendUntil("paused off", "unpaused", 1, 30);
        await Ask("savedataplay 60", "saved game .*autosave", 15);
        await Ask("autosave off", "autosave off");
    }

    /// <summary>
    /// Loads one of the world's saves, its main one or its newest. The game refuses while it is busy, so the command is
    /// repeated until it works.
    /// </summary>
    public Task Load(string save = "head") => SendUntil($"load {World} {save}", "loaded game", 10, 12);

    public Task Save() => SendUntil($"save {World}", $"saved game '{World.ToLowerInvariant()}'", 15, 4);

    public async Task<Match> Ask(string command, string pattern, int seconds = 10)
    {
        int from = Mark();
        await Send(command);
        return await WaitFor(pattern, from, seconds);
    }

    public async ValueTask DisposeAsync()
    {
        // Also called when every test was skipped and nothing was replaced.
        if (!_deployed)
        {
            return;
        }
        try
        {
            await Quit();
        }
        finally
        {
            await Restore();
        }
    }

    private async Task Quit()
    {
        if (_game is null)
        {
            return;
        }
        if (!_output.IsCompleted)
        {
            await Send("quit");
            try
            {
                await _output.WaitAsync(TimeSpan.FromSeconds(30));
            }
            // A game that does not close would keep its files locked, and could write its mod list after it is put back.
            catch (TimeoutException)
            {
                _game.Kill(entireProcessTree: true);
                await _output.WaitAsync(TimeSpan.FromSeconds(30));
            }
        }
        _game.Dispose();
        _game = null;
    }
}
