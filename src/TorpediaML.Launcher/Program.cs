using System.Diagnostics;
using System.Runtime.InteropServices;
using TorpediaML.Launcher;

string installDirectory = AppContext.BaseDirectory;
try
{
    // TorpediaML.exe and its TorpediaML folder can live anywhere. The game is in the folder named in
    // TorpediaML\game-path, else next to TorpediaML.exe, else in the default install folder.
    string gamePathFile = Path.Combine(installDirectory, "TorpediaML", "game-path");
    string gameDirectory = File.Exists(gamePathFile) ? File.ReadAllText(gamePathFile).Trim()
        : File.Exists(Path.Combine(installDirectory, "Torpedia.exe")) ? installDirectory
        : @"C:\Ahwoo\Games\Torpedia";
    string game = Path.Combine(gameDirectory, "Torpedia.exe");

    if (args is ["--extract-refs", string folder])
    {
        Bundle.ExtractAssemblies(game, Path.GetFullPath(folder));
        return 0;
    }

    // The loader starts TorpediaML.exe this way to restart the game after staging an update. The update can be applied
    // only once the game has exited and released the loader's files.
    if (args is ["--after-exit", string processId, .. string[] rest])
    {
        WaitForExit(int.Parse(processId));
        args = rest;
    }
    if (ApplyUpdate(installDirectory))
    {
        // The new TorpediaML.exe finishes the start, and deletes this one once it has exited.
        ProcessStartInfo next = new(Path.Combine(installDirectory, "TorpediaML.exe"), ["--after-exit", Environment.ProcessId.ToString(), .. args])
        {
            WorkingDirectory = installDirectory,
            UseShellExecute = false,
        };
        Process.Start(next)?.Dispose();
        return 0;
    }

    string loader = Path.Combine(installDirectory, "TorpediaML", "TorpediaML.Loader.dll");
    if (!File.Exists(game))
    {
        return Fail($"Torpedia.exe was not found in {gameDirectory}\n\nWrite the Torpedia game folder into {gamePathFile}.");
    }
    if (!File.Exists(loader))
    {
        return Fail($"{loader} was not found.\n\nKeep the TorpediaML folder next to TorpediaML.exe.");
    }

    // The variables are set on the game process only, so Torpedia.exe started directly stays unmodded.
    // DOTNET_STARTUP_HOOKS makes the runtime call the loader before the game's Main. Harmony cannot patch the
    // precompiled methods of the assemblies inside the bundle, so DOTNET_ReadyToRunExcludeList makes the runtime compile
    // those at run time while the framework keeps its precompiled code. If the bundle cannot be read,
    // DOTNET_ReadyToRun=0 makes the runtime compile every method at run time, so the game still starts modded.
    ProcessStartInfo start = new(game, args) { WorkingDirectory = gameDirectory, UseShellExecute = false };
    start.Environment["DOTNET_STARTUP_HOOKS"] = loader;
    try
    {
        start.Environment["DOTNET_ReadyToRunExcludeList"] = string.Join(';', Bundle.AssemblyNames(game));
    }
    catch (InvalidDataException)
    {
        start.Environment["DOTNET_ReadyToRun"] = "0";
    }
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

// The game's crash monitor is a child process that inherits the startup hook, so it also loads the loader DLL, and it may
// outlive the game for a moment. A locked file is retried for up to ten seconds; Apply finishes a partly moved stage.
static bool ApplyUpdate(string installDirectory)
{
    for (int attempt = 1; ; attempt++)
    {
        try
        {
            return StagedUpdate.Apply(installDirectory);
        }
        catch (Exception e) when ((e is IOException or UnauthorizedAccessException) && attempt < 20)
        {
            Thread.Sleep(500);
        }
    }
}

static void WaitForExit(int processId)
{
    try
    {
        using Process process = Process.GetProcessById(processId);
        process.WaitForExit();
    }
    catch (ArgumentException)
    {
        // The process has already exited.
    }
}

[DllImport("user32.dll", CharSet = CharSet.Unicode)]
static extern int MessageBoxW(nint window, string text, string caption, uint type);
