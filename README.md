# Open-SWR

An open-source reimplementation of a 1998 galactic 4X strategy game, built with Godot 4 and C#. The code name and code identifiers are `OpenSWR`.

**You need your own copy of the original game.** This repository contains no original assets. The game reads bitmaps, sounds, movies, text and data tables from your installation at runtime. Development uses the GOG release with the 25th Anniversary 1.02 mod. A plain GOG install also works through fallbacks, but has had less testing.

## What is there

- Readers for all of the original data formats: PE resources, bitmaps, RLE sprites, `.x` models, Smacker movies, advisor scripts and sprites, and the `*SD.DAT` / `*TB.DAT` tables.
- The strategy simulation: new-game setup, day tick, economy, production, fleets, missions, prisoners, uprisings, research, Jedi, story, Death Star, victory, knowledge views, messages, and save / load.
- Combat: assaults, bombardment, blockades, the automatic space battle engine, and the tactical 3-D battle ("take command").
- Two computer opponents: a port of the original AI, and the project's own OpenSWR AI.
- The advisor, with delegated production and garrison management.
- The front end, the strategy screen with its windows, finders, encyclopedia and map filters, the tactical screen, and a mods screen.

## Build and run

Requirements:
- .NET SDK 10 (the libraries target `net8.0`, the tests `net10.0`);
- Godot 4.7 .NET (mono) build;
- the original game installed.

```
dotnet build OpenSWR.sln
```

Run the game from the Godot editor (`godot/project.godot`), or from the command line with the Godot .NET binary:

```
godot --path godot
```

On first start the launcher asks for the game folder (the folder that contains `STRATEGY.DLL`). You can also set `OPENSWR_GAME_DIR`.

### Settings

Settings live in `settings.cfg` in Godot's user folder (on Windows `%APPDATA%\Godot\app_userdata\openswr\settings.cfg`). Use forward slashes in paths.

- `[game] dir`: the game folder.
- `[mods] dir`: the mods folder (default `user://mods`, or env `OPENSWR_MODS_DIR`).
- `[options] computer_opponent`: `0` for the original AI (default), `1` for the OpenSWR AI.
- In the launcher, open **Game Rules**, choose which events to keep and click **Apply**. All five start on. The launcher remembers your choices for future campaigns. Saves and replays keep their campaign's rules.
- The five `[options]` keys are `natural_disasters`, `resource_depletion`, `resource_discoveries`, `bounty_hunters` and `random_prisoner_escapes`. Disabling depletion still allows disaster damage. Disabling random escapes prevents timed and uprising escapes while leaving rescues and releases available.

### Saves and game logs

Open-SWR uses its own save format (JSON). Saves from the original game cannot be loaded, and saves from older Open-SWR versions are refused.

Each started or loaded game also writes a debug game log under `user://gamelogs`: the seed, settings, mods, every command of both sides, battle results and a checksum per day. Set `OPENSWR_GAME_LOG=0` to turn it off. With the log, a reported game can be played again exactly.

## Mods

Mods are folders of JSON files that change the game's data: add, override or remove ships, troops, facilities, characters, systems and sectors, and change parameters and tables. Records are named `base:<family>:<index>` (for example `base:capitalShip:65`), fields and parameters by name, and every number is decimal. Mods can bring their own pictures (PNG) and tactical models (glTF). Enable and order them on the mods screen (the Mods button on the main menu).

- `docs/modding.md`: the format, ids, fields, tables, limits and checks.
- `docs/modding-examples.md`: worked examples and common errors.

Mods made for v0.1.0 that use hex ids or offset field names (`unk30` and similar) no longer load: hex ids get an error that says what to write instead, old field names are reported as unknown fields (see the field tables in `docs/modding.md`).

## Tests

```
OPENSWR_GAME_DIR="<game dir>" dotnet test tests/OpenSWR.Tests
```

Tests that need the game files skip when the environment variables are missing; `OPENSWR_REQUIRE_GAME=1` turns those skips into failures. Some tests also need `OPENSWR_DUMP_DIR` (a resource dump of your install), which is not part of this repository.

`tools/aimatch` plays computer against computer games without a window (see `tools/aimatch/README.md`). The project uses it to measure the AI and to check that a code change leaves play unchanged.

## Layout

```
src/OpenSWR.Data     data readers and the mod loader (no Godot dependency)
src/OpenSWR.Sim      game state, rules, combat and both computer opponents (no Godot dependency)
tests/OpenSWR.Tests  test suite
godot/               Godot project: screens, UI, tactical 3-D
tools/aimatch        headless AI-against-AI matches and game-log replays
tools/drawdiff       compares drawing logs of the original and Open-SWR
tools/frida          tracing tool for the original executable (observation only)
docs/                modding guide and examples
```

## Clean room

The code is written from behaviour specifications and tests. One person reads the original executable and writes a specification; someone else writes the code from it, without seeing the executable. Neither the specifications nor any decompiled code are in this repository.

## Contributing

Bug reports are welcome, ideally with the game log attached. Code follows the Microsoft C# conventions: the build enforces `.editorconfig`, and `dotnet format` handles layout. A new gameplay rule needs a unit test.

## Legal

This is a fan project, not affiliated with or endorsed by the rights holders of the original game. All trademarks belong to their owners.

The code is licensed under the GNU General Public License v3.0 (`LICENSE`).
