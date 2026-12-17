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

    // The loader starts TorpediaML.exe this way to restart the game after staging an update. The update can be applied
    // only once the game has exited and released the loader's files.
    if (args is ["--after-exit", string processId, .. string[] rest])
    {
        WaitForExit(int.Parse(processId));
        args = rest;
    }
    if (ApplyUpdate(gameDirectory))
    {
        // The new TorpediaML.exe finishes the start, and deletes this one once it has exited.
        ProcessStartInfo next = new(Path.Combine(gameDirectory, "TorpediaML.exe"), ["--after-exit", Environment.ProcessId.ToString(), .. args])
        {
            WorkingDirectory = gameDirectory,
            UseShellExecute = false,
        };
        Process.Start(next)?.Dispose();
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
    // DOTNET_STARTUP_HOOKS makes the runtime call the loader before the game's Main. DOTNET_ReadyToRunExcludeList makes
    // the runtime compile the game's own assemblies at run time, so a patch is not bypassed where precompiled code has
    // inlined the patched method. The .NET framework keeps its precompiled code. TorpediaML.sh sets the same list.
    ProcessStartInfo start = new(game, args) { WorkingDirectory = gameDirectory, UseShellExecute = false };
    start.Environment["DOTNET_STARTUP_HOOKS"] = loader;
    start.Environment["DOTNET_ReadyToRunExcludeList"] = "Brutal.Box2D;Brutal.Buffers;Brutal.Collections;Brutal.Core;Brutal.Glfw;Brutal.Gli;Brutal.ImGui.Abstractions;Brutal.ImGui.Backends;Brutal.ImGui;Brutal.ImGui.Extensions;Brutal.ImPlot;Brutal.Interop;Brutal.Ktx;Brutal.Localization;Brutal.Logging;Brutal.Maths;Brutal.Memory;Brutal.Miniaudio;Brutal.Monitor.Common;Brutal.Monitor.Host;Brutal.Numerics;Brutal.OpenGl;Brutal.ShaderC;Brutal.Stb;Brutal.Strings;Brutal.Texture.Abstractions;Brutal.Texture;Brutal.Vulkan.Abstractions;Brutal.Vulkan;Torpedia;Torpedia.Profiling";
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
static bool ApplyUpdate(string gameDirectory)
{
    for (int attempt = 1; ; attempt++)
    {
        try
        {
            return StagedUpdate.Apply(gameDirectory);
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
