# Mod save data format

How TorpediaML keeps mod data inside a save. This is for changing the loader or writing a tool that reads saves. To
use save data from a mod, see [Save data](modding.md#save-data).

## Where it is

A save is a zip. TorpediaML adds one entry to it, `TorpediaML.GridBase.xml`, beside the game's own. The game never
reads it. The game writes the zip from scratch on every save, so the entry is in a save only when TorpediaML wrote it
there, and a save with no mod data has no entry.

## Layout

```xml
<?xml version="1.0" encoding="utf-8"?>
<TorpediaML Format="1">
  <Mods>
    <Mod Id="fisheries">
      <ThingData Id="524">
        <TankData KeepCount="6" Mode="Auto">
          <Rules>
            <Rule Id="a" Enabled="true" />
          </Rules>
        </TankData>
      </ThingData>
    </Mod>
  </Mods>
</TorpediaML>
```

- UTF-8 without a byte order mark, indented.
- `Mod` has the mod's id. There is one per mod that has data, loaded or not.
- `ThingData` has the thing's id, the one the game saves as `Id`. Ids come from one counter for the whole save, so the
  entry holds data for things on the vessel and in the level alike. A thing with no data has no `ThingData`.
- Each child of `ThingData` is one object of a mod's class, written by `XmlSerializer` and named by the class's XML
  root name. A `ThingData` holds at most one child of each name.
- The root declares no `xsi` or `xsd` namespace. An element that needs one, such as a null, declares it itself.

## Format

`Format` on the root is the number of this layout. It says nothing about the mods' own classes, which change without
it.

When reading an entry, the loader compares the number with the one it writes:

- **Higher:** the entry is not taken apart. Its bytes are written back unchanged on every save, mods read nothing and
  keep nothing in that world, and `TorpediaML.log` has an ERROR line that says to update TorpediaML.
- **Equal, lower or missing:** it is read as this layout.
- **Damaged** (not XML, a `Mod` or `ThingData` with no `Id`, an id or a `Format` that is not a number): the same as
  higher, with the cause in the ERROR line.

## When to raise it

The loader rebuilds the entry from `Mods/Mod/ThingData` and the elements inside each `ThingData`. Anything else in an
entry is gone when it saves. So raise `Format` for any change that a loader on the current number would misread or
drop:

- a section beside `Mods`
- an attribute on `Mod` or `ThingData` other than `Id`
- another key than the thing's id or the class's name
- another nesting

A loader that raises it must still read every lower number, or the saves people have lose their data on the next save.

Keep new data in this entry. A second entry in the zip has no guard: an older loader does not write it, so it is
dropped without a log line.

## Entries from the 0.7.0 previews

- `0.7.0-preview.1` wrote `<TorpediaML Version="1">` with another layout. It has no `Format`, reads as holding nothing,
  and is gone at the next save.
- `0.7.0-preview.2` wrote this layout as `Format="2"`, which reads as higher. Changing it to `Format="1"` makes it
  readable.
