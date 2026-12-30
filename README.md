# TorpediaML

TorpediaML (Torpedia Mod Loader) is an unofficial mod loader for Torpedia. The game's own mods are data only: XML defs listed in `mod.toml`.
With TorpediaML a mod folder can also carry a .NET DLL that runs inside the game.

TorpediaML changes nothing in the game install. Starting `Torpedia.exe` directly still gives
the unmodded game. Windows and Linux.

TorpediaML is a fan project. It is not affiliated with, endorsed by or supported by RocketWerkz Studios
Limited, the developer of Torpedia. Do not report problems with a modded game to them.

## For players

### Install

1. Download `TorpediaML-<version>.zip` from the [Releases page](https://github.com/TorpediaML/TorpediaML/releases).
2. Unzip it into the folder that holds the Torpedia game folder, usually `C:\Ahwoo\Games`. The zip holds one
   `TorpediaML` folder, which lands next to `Torpedia`:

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

On Linux, unpack `TorpediaML-<version>-linux.tar.gz` into the folder that holds the game folder, for example
`~/Games/Ahwoo`, and start the game with `TorpediaML/TorpediaML.sh`. The `TorpediaML` folder holds `TorpediaML.sh`
and an inner `TorpediaML` folder, which also contains `libclrjit.so`. Errors are printed to the terminal. Mods go
in `~/Documents/My Games/Torpedia/Mods`.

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
Without it the game disables the mod for that session and says why. A code mod that needs a newer TorpediaML than
yours is not loaded either, and `TorpediaML.log` says which version it needs; update TorpediaML to use it.

### Updates

When a newer TorpediaML is released, a popup in the game offers it shortly after the game starts. Update downloads
it while you wait, then Restart now closes the game and starts it again with the new version. Later on that last
step applies the update the next time you start `TorpediaML.exe` (`TorpediaML.sh` on Linux). Skip this version stops the popup until a newer
release comes out.

TorpediaML also checks each enabled mod whose author named its GitHub repository or listed it in the
[mod index](https://github.com/TorpediaML/TorpediaML-index), and lists the mods with a newer
release in one popup, each with a button that opens its release page. Check the mods to update, or Select all, and
press Update. Each checked mod downloads with a loading bar, then its row says Ready, or Not updated with the reason
below the list. When all are done, Restart now closes the game and starts it again with the new versions. Later uses
them the next time you start the game. Nothing is checked when the popup opens, so no mod is updated unless you choose
it. A mod's settings are kept when it is updated.

The check for TorpediaML asks GitHub for the latest release and sends nothing about you or your game. The check for
mods asks GitHub for the latest release of each of those repositories, or for the mod's entry in the mod index, which
GitHub also hosts, so GitHub can see which of those mods you have.
To turn either off, open Settings > TorpediaML in the game and turn off "Check for TorpediaML updates" or "Check for
mod updates", then press Apply. It takes effect at the next start. A `no-update` file in the inner `TorpediaML` folder,
which older versions read, turns the TorpediaML check off at the next start and is then removed.

At start the game waits up to 3 seconds for these checks before the main menu opens. On a slow connection, raise
"Seconds to wait for update checks at start" in Settings > TorpediaML, up to 20. A check that takes longer offers
nothing until the next start.

#### Preview versions

Preview versions let you try a TorpediaML or a mod before its release. They can carry breaking changes and can break
your saves, so they are off unless you turn them on. Settings > TorpediaML has "Use preview versions of TorpediaML" and
"Use preview versions of mods". Ticking either asks you to confirm; Cancel leaves it off. Press Apply and the matching
check runs at once, even when its update check is off, and the popup offers the newest preview or release. For
TorpediaML, Update and Restart now start the game again with the preview, and the mod check after that start lists
the mod previews when that option is on. A preview's version reads as `0.6.0-preview.1`, and the release `0.6.0`
replaces it through the normal update.

To go back, untick the option and press Apply. The popup then offers the latest release even though it is older than
the preview you have: Go back for TorpediaML, and a row marked go back for each mod. It is offered again at each start,
while the update check is on, until you take it. Going back with TorpediaML overwrites its files and leaves any file
only the preview had in place, unused; a mod's folder is replaced whole. A save made with a preview mod may not load
once that mod goes back. If a preview of TorpediaML fails before you can reach Settings, unzip the latest release over
your install as in the installation steps above.

### Mod settings

The game's Settings window, from the main menu or in a running game, has two more tabs: TorpediaML, with
TorpediaML's own settings, and Mod settings, where you pick an enabled code mod from the drop-down to see its
settings. The drop-down lists mods by name and has a search box. As with the game's own settings, Apply saves your changes, Default resets the settings shown to the mod's
defaults (press Apply to keep them), Discard puts back what is saved, and closing the window with changes not
applied asks first. TorpediaML keeps the values, and each mod's own files, in `Config\TorpediaML` in the folder that
holds the `Mods` folder, usually `Documents\My Games\Torpedia\Config\TorpediaML`.

### Uninstall

Delete the `TorpediaML` folder next to the game folder. Settings in `Config\TorpediaML` are left in place; delete
that folder too to remove them.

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
mod list order, and calls every public class that implements `ITorpediaMod`. A mod can keep its own values for a
device or an item in the player's save.

[Writing a code mod](docs/modding.md) goes from an empty folder to a mod running in the game, and covers the
API.

## Build TorpediaML

```
dotnet build
dotnet test
./scripts/release.ps1
```

The in-game tests in `tests/TorpediaML.InGameTests` are skipped unless `TORPEDIA_DIR` is set to a test copy of the
game that keeps its saves in its own `UserData` folder. They need a Debug build with `refs` present, and put back the
loader, mod list and TorpediaML settings they replace.

The update popup derives from a game type. The loader compiles against `refs/Torpedia.dll` when the game's assemblies
have been extracted there (`TorpediaML.exe --extract-refs refs`), and otherwise against `src/Torpedia.Stubs`, which
declares only what the loader uses and is never shipped. Release builds use the stubs. To use them with `refs`
present, add `-p:UseStubs=true`.

`scripts/release.ps1` writes `dist/TorpediaML-<version>.zip`, the same zip a release carries. On Linux it also
writes `dist/TorpediaML-<version>-linux.tar.gz`, which needs a C compiler for the stand-in `libclrjit.so` (see
`src/TorpediaML.Loader/JitLocator.cs`). The version is set once,
in `Directory.Build.props`.

To release, push a tag that is the version number, such as `0.2.0`. The workflow in `.github/workflows` builds,
tests and publishes the zip as a GitHub Release, using the tag as the version. A tag such as `0.6.0-preview.1` is
published as a pre-release, which only players with "Use preview versions of TorpediaML" are offered.
`scripts/preview.ps1 -Version 0.6.0` tags the current commit as the next preview of that version and pushes the tag.
Publishing the release `0.6.0` leaves the `0.6.0-preview.N` releases in place. Players with previews on are offered
the release over them. A pull request labelled `skip-changelog` is left out of the release notes.

## Licence

MIT, see [LICENSE](LICENSE). `0Harmony.dll` is Harmony and the libraries it includes, see
[THIRD-PARTY-NOTICES.txt](THIRD-PARTY-NOTICES.txt).