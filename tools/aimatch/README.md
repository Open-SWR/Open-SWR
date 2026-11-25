# aimatch

aimatch is a command-line benchmark. It plays the OpenSWR computer opponent against the original game's computer opponent and reports the result of each game. It runs only the plain .NET simulation (`OpenSWR.Sim`), so it needs neither Godot nor a display.

aimatch requires the original game. It reads the game definitions (`GData/*.DAT`) from your own installed copy at runtime; this repository contains no game files.

## Requirements

- .NET SDK 10 (aimatch targets `net10.0`; the libraries it uses target `net8.0` and build with the same SDK).
- An installed copy of the original game (for example the GOG release). The folder must contain `STRATEGY.DLL` and the `GData` folder.

### Install the .NET 10 SDK

- Windows: `winget install Microsoft.DotNet.SDK.10`, or the installer from https://dotnet.microsoft.com/download.
- macOS: `brew install --cask dotnet-sdk`, or the installer from https://dotnet.microsoft.com/download (Apple Silicon and Intel both work).
- Linux: your distribution's package (for example `sudo apt install dotnet-sdk-10.0` on Ubuntu, `sudo dnf install dotnet-sdk-10.0` on Fedora), or the script from https://dot.net/v1/dotnet-install.sh.

Check with `dotnet --version` (10.x).

## Get the game files on Linux or macOS

aimatch only reads the game's data files, so the Windows program itself never has to run. Copy the whole install folder from a Windows machine, or install it with Wine, Heroic, Lutris or CrossOver and point aimatch at that folder.

Linux and macOS file systems can be case-sensitive, and aimatch opens the original upper-case names (`GData`, `ABDCMSTB.DAT`, `STRATEGY.DLL`). Keep them exactly as installed; it will not find renamed or lower-cased files.

## Build

From the repository root:

```
dotnet build tools/aimatch -c Release -o out/aimatch
```

The command is the same on every system. The program is `out/aimatch/aimatch` (`aimatch.exe` on Windows); you can also run it with `dotnet out/aimatch/aimatch.dll` on any system.

You can also build and run in one step:

```
dotnet run --project tools/aimatch -c Release -- --games 2 --days 400
```

## Point it at the game

Set `OPENSWR_GAME_DIR` to the game folder:

- Windows, PowerShell: `$env:OPENSWR_GAME_DIR = "C:\GOG Games\<game folder>"`
- Windows, cmd: `set OPENSWR_GAME_DIR=C:\GOG Games\<game folder>`
- Linux and macOS, bash or zsh: `export OPENSWR_GAME_DIR="$HOME/Games/<game folder>"`

If the variable is missing, aimatch stops and tells you to set it.

## Run

```
aimatch [--games N] [--days D] [--galaxy 1|2|3] [--difficulty 0|1|2] [--seed S] [--csv out.csv]
        [--features none|list] [--slices F] [--parallel P] [--salt N] [--side alliance|empire]
aimatch --replay F [--live-ai] [--days D] [--slices F] [--csv out.csv]
```

Run `aimatch --help` (or any unknown argument) for the full usage text. The main options:

| Option | Meaning | Default |
|---|---|---|
| `--games N` | number of seeds; each seed is played twice, the OpenSWR AI once as each side | 3 |
| `--days D` | game length in days | 400 |
| `--galaxy 1\|2\|3` | galaxy size (small, medium, large) | 1 |
| `--difficulty 0\|1\|2` | difficulty | 1 |
| `--seed S` | first seed (S, S+1, ...); without it a fixed seed list, so runs repeat exactly | fixed list |
| `--side alliance\|empire` | play only the games with the OpenSWR AI on that side | both |
| `--salt N` | shifts the original AI's decision generator: same galaxies, other decisions | 0 |
| `--features LIST` | experimental OpenSWR AI steps under test, comma-separated, or `none` | none |
| `--parallel P` | games at once; output stays in game order | 1 |
| `--csv F` | one CSV line per game | none |
| `--slices F` | per-side time slices every 100 days as CSV, plus a comparison table | none |
| `--replay F` | plays a game log written by the game again and compares every day | |
| `--live-ai` | with `--replay`: the computer side decides again and its commands are compared with the log | |

The same build, options and seed always give the same games, with or without `--parallel`.

### Examples

Linux / macOS:

```
export OPENSWR_GAME_DIR="$HOME/Games/<game folder>"
./out/aimatch/aimatch --games 20 --days 2000 --side empire --parallel 2 --csv empire.csv
```

Windows (PowerShell):

```
$env:OPENSWR_GAME_DIR = "C:\GOG Games\<game folder>"
.\out\aimatch\aimatch.exe --games 20 --days 2000 --side empire --parallel 2 --csv empire.csv
```

Compare one experimental step against the default AI: run the same seeds twice, once without `--features` and once with the step's name, then compare the CSVs game by game. The step names are listed in `src/OpenSWR.Sim/Ai/OpenSWRAi.Features.cs` (empty when nothing is under test).

## Memory and time

Each game keeps a whole simulation in memory, and a 2000-day game can use more than 1 GB. Memory use grows with `--parallel`, so start at 1 or 2 and raise it only while the machine has memory to spare. A 2000-day game takes a few minutes on a desktop CPU.
