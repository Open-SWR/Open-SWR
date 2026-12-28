# Changelog

All changes between release tags. Newest first.

## v0.3.0 (2026-12-28)

- The new bridge launcher includes a Game Rules panel. Natural disasters, resource depletion, resource discoveries, bounty hunters and random prisoner escapes can each be turned off.
- All five events start enabled. The launcher remembers your choices for future games. Saves and replays retain the rules chosen for each campaign.
- The OpenSWR opponent improves target selection, scouting and coordinated fleet attacks.
- Player action logging is optional. Settings are saved atomically, and the game handles damaged resources and mod errors more reliably.

## v0.2.2 (2026-12-15)

Bug fixes:
- Command posts a character cannot hold are greyed out in the menu. Prisoners can no longer take command posts or Retire.
- The blockade message picture depends on which side is blockading.
- The strike result window lists each side's units on its own tab.
- A foiled mission's report names where the team is returning to, not the mission's target.
- The captured and escaped messages name where it happened, not where the captors are taking the prisoner.
- Tactical battles start paused, as in the original. The intro still plays.
- The Attack Fighters and Recover mission diagrams in tactical battles were swapped.

## v0.2.1 (2026-12-11)

- Fixes the Windows release build, which could not unpack Godot, so v0.2.0 has no downloads. Same game as v0.2.0.

## v0.2.0 (2026-12-11)

### Game
- Debug game log: each started or loaded game writes a log under `user://gamelogs` with the seed, settings, mods, controllers, every executed command of both sides, battle results and a checksum per day. Set `OPENSWR_GAME_LOG=0` to turn it off.
- Game replay: plays a game log again from its seed and compares days and battles, optionally with a live computer side.
- Save format 4 stores enums and command types by name. Saves from older versions are refused.
- Rule fixes:
  - Maintenance autoscrap now destroys the unit it picked.
  - Assassination can only kill minor characters.
  - The admiral bonus is computed in floating point, as in the original.
  - The garrison support timer is applied.
  - A system starts at most a limited number of sector waves per tick.
  - The victory check runs after the maintenance recompute and refund.
  - The battle commander is picked as in the original.
- Build-day estimates use each manager's share of the order.
- The status page shows the correct label for bombardment defence.
- The data readers, mod loader, saves and game-file handling reject damaged or unexpected input with clear errors instead of crashing.

### Computer opponents
- Original AI: when it is the stronger side, it now enters short-economy mode only when its economy is really short, as in the original (it used the looser test that only applies to keeping that mode). Strong computer opponents play more aggressively as a result.
- OpenSWR AI, rebuilt as a fixed list of decision steps with shared services; faster decisions through cached lookups and lists computed once per decision.
- OpenSWR AI behaviour now built in (the experiment flags of v0.1.0 are gone):
  - Rim-first expansion, wider diplomacy, energy claims, assault troops with generals and price checks, and contested generals.
  - Empire: blockades, fleet hunts, sieges of the Alliance headquarters, captures of key characters, Vader and general use, troop movement, fleet merging and late-game sweeps.
  - Alliance: guarded rests, line fleets of line ships and carriers, early bombardment, last sweeps and scouting when the Empire is nearly beaten, more attack groups while dominant, usable hangars, admirals for bombardment groups, releasing diplomats to win core neutrals, blockades and fleet hunts.
  - Both sides: counter-intelligence (threatened leaders move away, detectors foil enemy missions).
- OpenSWR AI fixes from an audit of its decisions, and a target's orbit wait ends when no waiting fleet is left there.

### Mods
- Mod record ids are written as `base:<family>:<index>` (for example `base:capitalShip:65`), and parameters by enum name or decimal id. Hex ids are refused with an error that says what to write instead.
- Record fields that had offset names now have real names: `combatValue`, `detection`, `speed`, `torpedoes`, `torpedoRange`, fighter `bombardment`, character `maintenanceCost`, and `unknown1` to `unknown3` for fields whose meaning is unknown. The old names (`unk30` and similar) are refused as unknown fields.
- Mods made for v0.1.0 need these ids and field names updated before they load.

### Code
- Readability: install ids are named in one table each and written in decimal, internal codes are enums without numbers, and there is no hex, no bit flags and no offsets outside the readers of the game's files.
- The Microsoft C# coding conventions are enforced by the build (`.editorconfig`, documentation of public members, no unused usings); layout is checked with `dotnet format`.
- A full rules review: dead code removed, long methods split, duplicates shared, repeated numbers named. Play is unchanged by these changes, checked with the AI benchmark, byte-equal reference saves and rendered screens.
- Large files are split by topic, and test files are named after the system they test.
- More tests for game formulas (repair, production, waves, blockades, missions, map filters, AI planners and strategy): 868 tests.
- MissionKind, GeneralParam and SideParam moved to OpenSWR.Data.
- Replay tests and trace vectors removed.

### Tools
- aimatch (computer against computer benchmark):
  - new options: salt for the original AI's decision seed, a side filter, and `--replay` for game logs
  - new probes and reports, including assault losses, maintenance overruns, retake speed, role mix, character losses, Empire objective scores and an Alliance score line
  - a README on building and running aimatch on Windows, Linux and macOS
- `tools/dllhash.sh`: deterministic build and checksum of every project DLL, to prove a change leaves the code the same.

### Docs
- README: computer opponent choice, settings file, game logs and mods.

## v0.1.0 (2026-11-10)

First public release.
