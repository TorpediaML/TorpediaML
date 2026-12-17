# TorpediaML

TorpediaML (Torpedia Mod Loader) is an unofficial mod loader for Torpedia. The game's own mods are data only: XML defs listed in `mod.toml`.
With TorpediaML a mod folder can also carry a .NET DLL that runs inside the game.

TorpediaML changes nothing in the game install. Starting `Torpedia.exe` directly still gives
the unmodded game. Windows only.

TorpediaML is a fan project. It is not affiliated with, endorsed by or supported by RocketWerkz Studios
Limited, the developer of Torpedia. Do not report problems with a modded game to them.

## For players

### Install

1. Open the Torpedia game folder, usually `C:\Ahwoo\Games\Torpedia`.
2. Download `TorpediaML-<version>.zip` from the [Releases page](https://github.com/TorpediaML/TorpediaML/releases) and unzip it into that folder, so
   that the game folder holds:

   ```
   Torpedia.exe
   TorpediaML.exe
   TorpediaML\TorpediaML.Loader.dll
   TorpediaML\0Harmony.dll
   ```

3. Start the game with `TorpediaML.exe`. Any arguments are passed on to the game. The main menu shows the running
   TorpediaML version in its bottom-right corner.

### Load mods

> **Warning:** a code mod runs with the same access to your PC as you have. It can read your files, use the
> network and start programs, and TorpediaML cannot limit it. Install code mods only from people you trust. This
> includes updates: an update can add code to a mod that had none, and it runs the next time you start the game.

Mods go in `Documents\My Games\Torpedia\Mods`, one folder for each mod. They do not go in the game folder or its
`TorpediaML` folder. Create the `Mods` folder if it is not there. `mod.toml` must be directly inside the mod's own
folder:

```
Documents\My Games\Torpedia\Mods\
  SomeMod\
    mod.toml
    Code\SomeMod.dll
```

Then start the game with `TorpediaML.exe` and enable the mod in the game's mod list. A code mod needs TorpediaML.
Without it the game disables the mod for that session and says why.

### Updates

When a newer TorpediaML is released, a popup in the game offers it shortly after the game starts. Update downloads
it while you wait, then Restart now closes the game and starts it again with the new version. Later on that last
step applies the update the next time you start `TorpediaML.exe`. Skip this version stops the popup until a newer
release comes out.

The check asks GitHub for the latest release and sends nothing about you or your game. To turn it off, create an
empty file named `no-update` in the `TorpediaML` folder.

### Uninstall

Delete `TorpediaML.exe` and the `TorpediaML` folder.

### Logs

TorpediaML writes `TorpediaML.log` next to the game's own logs, in `Documents\My Games\Torpedia\Logs`.
It lists which code mods loaded and any that failed. Each launch starts a new log and keeps the one before it as
`TorpediaML.previous.log`.

The logs contain folder paths, which can include your Windows user name. Check them before you share them.

If Windows Security's Controlled folder access is on, allow `Torpedia.exe` to change protected folders, or
neither the game nor TorpediaML can write their logs.

## For modders

`TorpediaML.exe` starts `Torpedia.exe` with two environment variables, set for that process only:
`DOTNET_STARTUP_HOOKS` loads `TorpediaML.Loader.dll` before the game starts, and `DOTNET_ReadyToRun=0` lets
Harmony patch game methods. When the game has read its mod list, TorpediaML loads the DLLs in the `Code` folder
of each enabled mod, in mod list order, and calls every public class that implements `ITorpediaMod`.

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

`scripts/release.ps1` writes `dist/TorpediaML-<version>.zip`, the same zip a release carries. The version is set once,
in `Directory.Build.props`.

To release, push a tag that is the version number, such as `0.2.0`. The workflow in `.github/workflows` builds,
tests and publishes the zip as a GitHub Release, using the tag as the version.

## Licence

MIT, see [LICENSE](LICENSE). `0Harmony.dll` is Harmony and the libraries it includes, see
[THIRD-PARTY-NOTICES.txt](THIRD-PARTY-NOTICES.txt).