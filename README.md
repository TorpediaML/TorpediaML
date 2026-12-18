# TorpediaML

TorpediaML (Torpedia Mod Loader) is an unofficial mod loader for Torpedia. The game's own mods are data only: XML defs listed in `mod.toml`.
With TorpediaML a mod folder can also carry a .NET DLL that runs inside the game.

TorpediaML changes nothing in the game install. Starting `Torpedia.exe` directly still gives
the unmodded game. Windows and Linux.

TorpediaML is a fan project. It is not affiliated with, endorsed by or supported by RocketWerkz Studios
Limited, the developer of Torpedia. Do not report problems with a modded game to them.

## For players

### Install

1. Open the folder that holds the Torpedia game folder, usually `C:\Ahwoo\Games`, and create a folder named
   `TorpediaML` there, next to `Torpedia`.
2. Download `TorpediaML-<version>.zip` from the [Releases page](https://github.com/TorpediaML/TorpediaML/releases) and unzip it into that new folder, so
   that you have:

   ```
   Ahwoo\Games\
     Torpedia\
       Torpedia.exe
     TorpediaML\
       TorpediaML.exe
       TorpediaML\TorpediaML.Loader.dll
       TorpediaML\0Harmony.dll
   ```

3. Start the game with `TorpediaML.exe`. Any arguments are passed on to the game. The main menu shows the running
   TorpediaML version in its bottom-right corner. If the `Torpedia` folder is not next to the `TorpediaML` folder,
   a message says where TorpediaML looked.

Do not put TorpediaML inside the `Torpedia` folder. A game update deletes every file there that the game does not
ship, including TorpediaML. An older install inside the game folder still starts, but move it out before the next
game update.

On Linux, create the `TorpediaML` folder next to the game folder, for example `~/Games/Ahwoo/TorpediaML` beside
`~/Games/Ahwoo/Torpedia`, unpack `TorpediaML-<version>-linux.tar.gz` into it, and start the game with
`./TorpediaML.sh`. The folder then holds `TorpediaML.sh` and the `TorpediaML` folder, which also contains
`libclrjit.so`. Errors are printed to the terminal. Mods go in `~/Documents/My Games/Torpedia/Mods`.

### Load mods

> **Warning:** a code mod runs with the same access to your PC as you have. It can read your files, use the
> network and start programs, and TorpediaML cannot limit it. Install code mods only from people you trust. This
> includes updates: an update can add code to a mod that had none, and it runs the next time you start the game.

Mods go in `Documents\My Games\Torpedia\Mods`, one folder for each mod. They do not go in the game folder or the
`TorpediaML` folder. Create the `Mods` folder if it is not there. `mod.toml` must be directly inside the mod's own
folder:

```
Documents\My Games\Torpedia\Mods\
  SomeMod\
    mod.toml
    Code\SomeMod.dll
```

Then start the game with `TorpediaML.exe` (`TorpediaML.sh` on Linux) and enable the mod in the game's mod list. A code mod needs TorpediaML.
Without it the game disables the mod for that session and says why.

### Updates

When a newer TorpediaML is released, a popup in the game offers it shortly after the game starts. Update downloads
it while you wait, then Restart now closes the game and starts it again with the new version. Later on that last
step applies the update the next time you start `TorpediaML.exe` (`TorpediaML.sh` on Linux). Skip this version stops the popup until a newer
release comes out.

The check asks GitHub for the latest release and sends nothing about you or your game. To turn it off, create an
empty file named `no-update` in the inner `TorpediaML` folder, next to `TorpediaML.Loader.dll`.

### Uninstall

Delete the `TorpediaML` folder next to the game folder.

### Logs

TorpediaML writes `TorpediaML.log` next to the game's own logs, in `Documents\My Games\Torpedia\Logs`.
It lists which code mods loaded and any that failed. Each launch starts a new log and keeps the one before it as
`TorpediaML.previous.log`.

Every line has the time, the level, who wrote it in brackets, and the message. `[TorpediaML]` is the loader and
any other name is a mod's id:

```
12:50:19.865  INFO [TorpediaML] botany: TorpediaBotany.BotanyMod.OnLoad ran
12:50:19.878  WARN [samplemod] settings.toml not found, using the defaults
12:50:19.919 ERROR [TorpediaML] samplemod failed to load and was skipped: System.InvalidOperationException: ...
```

#### Reporting a crash

A game started through TorpediaML is marked as modded in the game's own log, `Torpedia.<date>-<time>.<number>.log`,
with the loader version and the enabled code mods:

```
12:51:04.429  INFO [TorpediaML] this game is modded: TorpediaML 0.2.0, code mods: botany, fisheries
```

The game's crash log, `Torpedia.<date>-<time>.<number>.previous-crash.log`, carries the same line without the
time and level, and carries it again just above the error when the crash was an unhandled exception:

```
[TorpediaML] this game is modded: TorpediaML 0.2.0, code mods: botany, fisheries
Unhandled exception System.InvalidOperationException: ...
```

Starting `Torpedia.exe` directly writes no such line. If a crash only happens when the game is started through
TorpediaML, report it to the mod's author or to TorpediaML with `TorpediaML.log`, not to the game's developers.
What mods log goes to `TorpediaML.log` only, so a crash log alone does not show it.

The logs contain folder paths, which can include your Windows user name. Check them before you share them.

If Windows Security's Controlled folder access is on, allow `Torpedia.exe` to change protected folders, or
neither the game nor TorpediaML can write their logs.

## For modders

`TorpediaML.exe` (`TorpediaML.sh` on Linux) starts the game with two environment variables, set for that process
only:
`DOTNET_STARTUP_HOOKS` loads `TorpediaML.Loader.dll` before the game starts, and `DOTNET_ReadyToRunExcludeList`,
set to the game's own assemblies, lets Harmony patch game methods while the .NET framework keeps its precompiled
code. When the game has read its mod list, TorpediaML loads the DLLs in the `Code` folder of each enabled mod, in
mod list order, and calls every public class that implements `ITorpediaMod`.

[Writing a code mod](docs/modding.md) goes from an empty folder to a mod running in the game, and covers the
API.

## Build TorpediaML

```
dotnet build
dotnet test
./scripts/release.ps1
```

The update popup derives from a game type. The loader compiles against `refs/Torpedia.dll` when the game's assemblies
have been extracted there (`TorpediaML.exe --extract-refs refs`), and otherwise against `src/Torpedia.Stubs`, which
declares only what the loader uses and is never shipped. Release builds use the stubs. To use them with `refs`
present, add `-p:UseStubs=true`.

`scripts/release.ps1` writes `dist/TorpediaML-<version>.zip`, the same zip a release carries. On Linux it also
writes `dist/TorpediaML-<version>-linux.tar.gz`, which needs a C compiler for the stand-in `libclrjit.so` (see
`src/TorpediaML.Loader/JitLocator.cs`). The version is set once,
in `Directory.Build.props`.

To release, push a tag that is the version number, such as `0.2.0`. The workflow in `.github/workflows` builds,
tests and publishes the zip as a GitHub Release, using the tag as the version.

## Licence

MIT, see [LICENSE](LICENSE). `0Harmony.dll` is Harmony and the libraries it includes, see
[THIRD-PARTY-NOTICES.txt](THIRD-PARTY-NOTICES.txt).