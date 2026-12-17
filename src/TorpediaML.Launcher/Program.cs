using System.Diagnostics;
using System.Runtime.InteropServices;
using TorpediaML.Launcher;

string gameDirectory = AppContext.BaseDirectory;
string game = Path.Combine(gameDirectory, "Torpedia.exe");
try
{
    if (args is ["--extract-refs", string folder])
    {
        Bundle.ExtractAssemblies(game, Path.GetFullPath(folder));
        return 0;
    }

    string loader = Path.Combine(gameDirectory, "TorpediaML", "TorpediaML.Loader.dll");
    if (!File.Exists(game))
    {
        return Fail($"Torpedia.exe was not found in {gameDirectory}\n\nPut TorpediaML.exe and the TorpediaML folder in the Torpedia game folder.");
    }
    if (!File.Exists(loader))
    {
        return Fail($"{loader} was not found.\n\nCopy the TorpediaML folder into the Torpedia game folder next to TorpediaML.exe.");
    }

    // Both variables are set on the game process only, so Torpedia.exe started directly stays unmodded.
    // DOTNET_STARTUP_HOOKS makes the runtime call the loader before the game's Main. DOTNET_ReadyToRun=0 makes the
    // runtime compile the game's methods at run time, because Harmony cannot patch the precompiled ones.
    ProcessStartInfo start = new(game, args) { WorkingDirectory = gameDirectory, UseShellExecute = false };
    start.Environment["DOTNET_STARTUP_HOOKS"] = loader;
    start.Environment["DOTNET_ReadyToRun"] = "0";
    Process.Start(start)?.Dispose();
    return 0;
}
catch (Exception e)
{
    return Fail(e.Message);
}

// The launcher has no console, so an error is shown in a message box. 0x10 is the error icon.
static int Fail(string message)
{
    MessageBoxW(0, message, "TorpediaML", 0x10);
    return 1;
}

[DllImport("user32.dll", CharSet = CharSet.Unicode)]
static extern int MessageBoxW(nint window, string text, string caption, uint type);
