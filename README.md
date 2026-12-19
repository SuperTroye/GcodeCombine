# GcodeCombine

[![Build and test](https://github.com/SuperTroye/GcodeCombine/actions/workflows/build.yml/badge.svg)](https://github.com/SuperTroye/GcodeCombine/actions/workflows/build.yml)

A small desktop app that joins several G-code files into one program, with a tool change between each file.

Fusion 360 for Personal Use doesn't allow tool changes inside one posted program, so each tool has to be posted as its own file. GcodeCombine merges those files back into a single job. It was written for a Shapeoko running GRBL, and it also supports LinuxCNC.

Runs on Windows, macOS and Linux (Avalonia UI, .NET 10).

## What it does

For each pair of files it:

1. Keeps the first file's toolpath and removes its end sequence (retract/home moves, `M30`, `%`).
2. Inserts a tool change block.
3. Appends the next file without its `%` and program number. Its setup lines (`G90`, `G17`, `G20`/`G21`, `G43`, ...) are kept so the machine is put back in a known state.

The last file keeps its end sequence, so the merged program ends normally.

### The injected tool change

With the GRBL preset, a tool change looks like this:

```gcode
(========================================)
(TOOL CHANGE 1: T1 to T2 for Chamfer)
(========================================)
M5
G28 G91 Z0 (Retract Z to the G28 height)
G90
(MSG, Change to T2 for Chamfer)
M0 (Change to T2 for Chamfer, then resume)
(========================================)
```

`M5` and `G90` are always added, whatever commands you configure. `(MSG, ...)` is shown as a message in LinuxCNC and treated as a comment by GRBL.

### Safety checks

The merge is refused, and nothing is written, if:

- The files use different units (`G20` vs `G21`).
- A later file has no tool (`T`), tool change (`M6`) or spindle start (`M3`/`M4`).
- The `M0` pause is turned off and a later file has no `M6`, so nothing would stop the machine for the tool change.
- A file has no toolpath before its end sequence.
- The output file is one of the input files.

It warns (but still merges) if:

- Two files in a row use the same tool number. Some senders skip the tool change prompt and tool length probe when the number doesn't change, so give each tool its own number in Fusion.
- A file has no `G20`/`G21`, so its units can't be checked.

After each merge the log lists every file's tools, spindle speed, units, work offset and line count.

## G-code flavors

| Flavor | Pause | Retract | Notes |
| --- | --- | --- | --- |
| GRBL (Shapeoko / Carbide Motion) | `M0` | `G28 G91 Z0` | Stops even if the sender ignores `M6`. Senders that prompt on `M6` will stop twice. |
| LinuxCNC | none | `G53 G0 Z0` | LinuxCNC's `M6` already stops and prompts for the tool. Change the retract if machine Z0 isn't fully retracted on your machine. |

Picking a flavor fills in the settings. You can still edit them before merging.

## Using it

1. Post each tool from Fusion as its own file, all in the same units.
2. Add the files (Add..., or drag them onto the list) and put them in cutting order.
3. Check the output name. By default it's `combined_<first>_<second>.nc` next to the first file, and it follows the list order until you choose your own name.
4. Pick the G-code flavor and adjust the tool change commands if needed.
5. Click **Merge** and read the log and any warnings.

Always check the merged file in a simulator or with an air cut before running it on stock.

## Building

Requires the [.NET 10 SDK](https://dotnet.microsoft.com/download).

```sh
dotnet build
dotnet run --project src/GcodeCombine
dotnet test
```

## Project layout

```
src/
  GcodeCombine/        Avalonia desktop app
  GcodeCombine.Core/   Merge logic and G-code parser (no UI)
  sample/              Real Fusion 360 GRBL output (Plates, Chamfer)
test/                  xUnit tests, including merges of the sample files
```

## Limitations

- The parser reads plain G-code words and comments. LinuxCNC O-word subroutines, bracket expressions and named parameters are copied through unchanged, but they aren't understood, so the summary could misread them.
- Spindle-stop removal ("Skip spindle stop") only removes lines that contain nothing but `M5`.
