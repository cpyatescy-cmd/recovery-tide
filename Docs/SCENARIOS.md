# Command Scenarios, Demos & Capture CLI

All flags are passed after `--` (or anywhere in the raw command line). Examples target the Windows player; the WebGL build runs the interactive title flow with no flags.

## Launch modes

| Flag | Result |
| --- | --- |
| *(no flags, Windows)* | Title / command briefing screen with live AI XO briefing. `START CAMPAIGN`, `CONTINUE`, `WATCH AI COMMAND DEMO`, `COMMAND SCENARIOS`, `SETTINGS`, `CREDITS`. |
| `--title=0` | Skip the title and drop straight into the tactical view (old behaviour). |
| `--title=1` | Force the title screen (also works with `--shot=` for captures). |
| `--scenario=regional` | Regional Command (L1): region 0 combined, 5/5 Secured, live convoys/ZAM/projects; camera on the Regional board; REGION drawer open. |
| `--scenario=national` | National Command (L2): country 0 combined, National Command Post stocked, cyber panel, freight queue, T3 research; NATION drawer open. |
| `--scenario=continental` | Continental board (L3 preview; forced-tier camera): continent 0 combined. |
| `--scenario=global` | Global Command (L4): global mandate, active Trade Blockade on country 0, pending coup telegraph, lift queue, projects; GLOBE drawer open. |
| `--autoplay=<seconds>` | Hands-off smoke: closes the title, sets 4× speed, enables AI autopilot, runs for the given real seconds, logs `[RecoveryTide] autoplay done: …` and quits. Combine with `--audiolog=1` to log first-fire of every audio clip. |
| `--mute=1` | Start muted. `--audiotest=1` logs the offline audio synthesis self-test. |
| `--seed=<int>` | Campaign seed (default `20261218`). |
| `--save-dir=<dir>` | Override the save folder (default `Application.persistentDataPath/saves`). |

> **Honesty note:** Scenarios are accelerated *command states* for instant access to every tier, not fresh campaigns and not persisted as campaign saves. The Continental scenario uses the preview camera override (`ForcedMaxTier=3`) when the underlying sim is at L1.

## Demo fixtures (`--demo=<name>`, pauses the sim for capture)

| Demo | State |
| --- | --- |
| `tactical` | Start of the local campaign after a recover + move order at t=17 s, camera d=60. |
| `closeup` | Unit close-up at d=12 (ENG-1 + TRK-1 selected). |
| `overview_secured` | MVP bot driven to Secured, overview d=170. |
| `raid` | Bot drives to the first raider wave close to the Camp, camera d=64. |
| `event_modal` | First local event modal open over a bot-built base. |
| `ai_xo` | Bot plays to the first executable AI XO recommendation, AI XO panel open. |
| `ai_autopilot` | 180 s of local + regional bot policy, autopilot flagged on, AI XO panel open. |
| `settings` | Pause menu with the Settings block open (audio sliders, mute, HUD size, coach toggle). |
| `regional_board` | RegionalBot combines region 0 (L1) and frames the Regional board. |
| `national_board` / `national_cyber` | National fixture (L2) with/without a revealed cyber attack, freight and project. |
| `continental_board` | Continental board (tier 3 preview). |
| `globe_command` / `globe_wmd` | Global fixture (L4) with blockade + coup telegraph / WMD ultimatum modal. |

## Capture recipe

```powershell
$exe = "Build\RecoveryTide.exe"
$common = "-force-d3d11 -screen-width 1400 -screen-height 900 -screen-fullscreen 0"
# title screen
Start-Process $exe -ArgumentList "$common -- --shot=`"$PWD\Docs\previews\h_title.png`" --shot-frames=34 --title=1" -Wait
# AI XO panel
Start-Process $exe -ArgumentList "$common -- --shot=`"$PWD\Docs\previews\h_ai_xo.png`" --shot-frames=34 --demo=ai_xo" -Wait
# Command scenario
Start-Process $exe -ArgumentList "$common -- --shot=`"$PWD\Docs\previews\h_scenario_regional.png`" --shot-frames=34 --scenario=regional" -Wait
```

The player writes `[RecoveryTide] screenshot saved: <path>` and exits. Captures are deterministic for a given seed and frame count.
