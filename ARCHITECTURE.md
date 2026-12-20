# Architecture — Recovery Tide: Logistics Command

> Unity 6 (`6000.7.1f1`) · URP `17.7.0` · C# · Windows x64 + WebGL2 · offline, deterministic, procedural.

## 1. Design goals

1. **Deterministic simulation core** that runs identically in the editor, in the player, in WebGL and headlessly under `csc.exe` — no Unity types, no wall-clock, no `System.Random`, no culture-dependent formatting.
2. **One simulation, many views**: local tactical diorama, four strategic boards, the HUD, the AI XO and the audio director are all read-only projections of the same `RecoverySim` state.
3. **Commands are a validated API**: human input, HUD buttons, demos, bots and the AI XO all mutate state through the same `RecoverySim` command methods (which return `bool` + exact refusal strings from GDD §17.3).
4. **Zero runtime dependencies**: no packages beyond built-in Unity modules + URP; no network; all art and audio are code.

## 2. Module map

```
┌───────────────────────────────────────────────────────────────────────────────────────┐
│  Assets/Scripts/Core   (UnityEngine-free, C# 5 compatible)                            │
│  Balance.cs (all tuning constants & tables) · CampaignLayout.cs (135 zones/27 regions/│
│  9 countries/3 continents, names, seed formulas) · Rng.cs (xorshift32 streams)         │
│  WorldData.cs (WorldData, ZoneLayout, RoadCurve, WaterCurve, FieldParcel…)             │
│  WorldGen.cs (deterministic 96×96 zone generator: hydro, roads/bridges, layout, POIs,  │
│  Decorate) · WorldPainter.cs (paint helpers) · SaveSchema.cs                          │
└───────────────┬───────────────────────────────────────────────────────────────────────┘
                │ referenced by
┌───────────────▼───────────────────────────────────────────────────────────────────────┐
│  Assets/Scripts/Sim   (UnityEngine-free, C# 5 compatible, fixed DT = 0.05 s)          │
│  RecoverySim.cs (root state machine, StartLocalCampaign/Load/Save/Digest/Tick)        │
│  SimState.cs (CampaignState, ZoneState, RegionState, CountryState, GlobeState, …)     │
│  Economy.cs (daily tick, meters, power, raids, local events)                          │
│  SimLocal.cs (buildings/units/sites/orders/combat) · SimConvoy.cs (convoys, ZAM,      │
│  auto-supply, ambush, task forces, expeditions) · SimRegion.cs                         │
│  SimNational.cs (natcap, stockpile, freight, cyber ops, RRG, recon flight, projects)  │
│  SimGlobal.cs (continents, globe, reserve/lift, JTF, Still Water, attacks, WMD, GRI)  │
│  Directors.cs (local raid director) · Commands.cs (validated command API)              │
│  Queries.cs (HudSnapshot + strategic/view DTOs) · SaveIo.cs (JSON save/load, digest)   │
└───────────────┬───────────────────────────────────────────────────────────────────────┘
                │ read-only projection + command calls
┌───────────────▼───────────────────────────────────────────────────────────────────────┐
│  Assets/Scripts/Unity  (MonoBehaviours + IMGUI + procedural meshes/audio)             │
│  Boot.cs            scene entry: CLI flags, lighting, world build, sim/controller/HUD,  │
│                     scenarios, demos, autoplay smoke, screenshots                       │
│  GameController.cs  real-time clock → sim.Tick(), input (LMB/RMB/hotkeys), selection,   │
│                     build ghost, entity views, save/load, AI autopilot hook, actions    │
│  GameHud.cs + GameHudHackathon.cs (partial)  IMGUI HUD, drawers, modals, title screen,  │
│                     coach-marks, AI XO panel, pause/settings, outcome screens           │
│  HudTheme.cs        procedural IMGUI styles, buttons, sliders, tooltips                  │
│  AiAdvisor.cs       in-game AI XO: ranked recommendations + forecast from live state    │
│  AudioDirector.cs   procedural PCM synthesis (39 clips) + event detection + mixer        │
│  CameraMath.cs / CameraRig.cs  one continuous camera d=2…2000, 5 tiers, lock clamps      │
│  WorldView.cs + WorldModels*.cs  local 96×96 diorama, entity views, FX overlays,         │
│                     procedural mesh library (buildings, units, raiders, POIs, sites,     │
│                     nature, FX)                                                          │
│  StrategicView.cs + StrategicModels.cs  4 strategic 3D boards + markers/tokens/arcs      │
│  DemoBot.cs / DemoRegionalBot.cs  commander bot policies compiled into the player       │
└───────────────────────────────────────────────────────────────────────────────────────┘
        ▲                                                         ▲
        │ Assets/Editor                                          │ Tools/LocalPreview
   RecoveryProjectBuilder (Windows + WebGL builds)          csc headless harnesses:
   RecoveryTestRunner (RunAll pipeline)                      run_core_tests.ps1  → CoreTests.cs
   RecoveryGameplayTests (in-editor bridge)                  run_sim_tests.ps1   → SimTests.cs + SimBot.cs + SimRegionalBot.cs
```

## 3. Simulation model

- **Fixed tick**: `DT = 0.05 s`; the controller accumulates real time × speed (1/2/4) and calls `sim.Tick()` (max 40 ticks per frame). Paused/modal states stop ticking while the camera stays live.
- **RNG**: xorshift32 streams seeded with FNV-1a of `RT:{campaignSeed}:{c}:{k}:{r}:{z}` plus fixed salts per subsystem; every draw site has a stable tag audited by CoreTests.
- **Scale**: 135 zones (3 continents × 3 countries × 3 regions × 5 zones) exist as data; the home zone starts Direct, outer zones start Locked/Unentered and are opened by Expeditions / Task Force Operations / Country Packages.
- **Meters & economy**: 8 stock resources (food, water, meds, mats, fuel, ammo, parts, personnel), power flow model, Control/Stability/Threat meters, recovery sites, caches, recipes, 27 techs, 17 projects.
- **Directors** (adversarial AI): local raid director; regional interdiction/ambush rolls; national cyber-ops director (6 attack kinds, telegraphs, counters, spoofed orders, audit); global rogue-ops director (7 kinds, telegraphs, counter-cards, escalation/deterrence/capacity, WMD ultimatum).
- **Combine ladder**: combine region (3 contiguous Secured + Regional Hub + `regional_net`) → country (15/15 Secured + `national_authority` + natcap) → continent (≥2 combined countries + `continental_charter`) → globe (≥2 continents + `global_mandate`) → victory (all 3 continents combined, Capacity ≤ 0, GRI ≥ 70).

## 4. Determinism & save/load

- `Sim` and `Core` compile without `UnityEngine`. CoreTests/A6-style audits check for `System.Random`, `DateTime`, `Environment.TickCount` and unordered iteration in the sim assembly.
- Save file: canonical JSON, schema v1, atomic temp-file write, includes RNG stream states and C24 steering state; loading mid-run reproduces the uninterrupted digest (asserted by SimTests).
- Snapshot DTOs (`HudSnapshot`) are pure data built on demand; the HUD never mutates state directly, only via `GameController.HandleHudAction` → `RecoverySim`.

## 5. Rendering, HUD and world generation

- **World generation** (`WorldGen.Generate`) is deterministic per zone: terrain raster → hydro (river/lakes) → roads & bridges → layout (core pad, key sites, standard POIs, gates) → biome painting → Decorate (trees/props/massing/fields). `LayoutHash` for the home seed is pinned by CoreTests.
- **Procedural meshes**: `WorldModels` is a partial class split by domain (`Buildings`, `Units`, `Sites`, `Nature`, `Fx`); vertex-colour flat-shaded low-poly rendered with custom URP shaders (`RecoveryTide/LitTexture` for the painted ground, `RecoveryTide/VertexLit` for meshes). Home zone: 116,589 tris across ground + details + overlay; diorama build ~0.10–0.13 s.
- **Strategic boards**: `StrategicView` lays out cut-earth plates for Regional/National/Continental and an orbital-style globe for Global, with settlement dioramas, crown pins, hub/natcap miniatures, convoy/freight truck tokens and attack arcs; driven by `BoardSignature` so meshes rebuild only when the visible state changes.
- **HUD**: IMGUI reference canvas 1400×900 scaled to the window (`min(w/1400, h/900)`, optional 88% HUD size). Top bar (tier badge, zoom bar, clock, speed, 8 resource chips, Control/Stability/Threat/Power/Intel meters, MENU), left objectives/alerts/log, right selection inspector or zone summary, bottom tab strip with 10 drawers, minimap, camera cluster, ghost banner, tooltips, event modal, WMD modal, title screen, pause/settings, controls overlay (F1), AI XO panel (F2), coach-marks, outcome screen.
- **WebGL**: custom `Assets/WebGLTemplates/RecoveryTide/index.html` full-window canvas, dark loading card, progress bar, fullscreen button, IndexedDB save sync. Built with `RecoveryProjectBuilder.BuildWebGL` (`-buildTarget WebGL`), compression disabled for static hosting.

## 6. In-game AI XO

| Part | File | Behaviour |
| --- | --- | --- |
| Planner | `AiAdvisor.cs` | Pure read of `RecoverySim` + `HudSnapshot`; ranks top-3 advice by confidence across defence, build (uses the bot's validated slot finder), research, restore/recover/haul, training, regional TF ops, cyber counters, global telegraphs, combines; advisory-only tips when nothing is executable; forecast lines. Returned advice carries a `Func<string>` that calls the public sim command API. |
| Panel | `GameHudHackathon.cs` | `DrawAiXoPanel`, title briefing card; EXECUTE buttons report refusals as toasts via `ExecuteAdvice`. |
| Autopilot | `GameController.cs` + `DemoBot.cs`/`DemoRegionalBot.cs` | When `Autopilot` is on, every tick where `TickCount % 40 == 0`, `RegionalBot.LiveStep(sim, rb, false)` runs (local `SimBots.MvpStep` + regional policy); blocking local event modals are resolved with option 0 so a hands-off run never stalls. Deterministic: reads sim state only; bridge test asserts repeat digests match. |
| Attract mode | Title → **WATCH AI COMMAND DEMO** | Starts autopilot + opens AI XO for a live hands-off demo. |

## 7. Audio pipeline

`AudioDirector` (MonoBehaviour created by `Boot.Awake`):
1. **Synthesis** (`RenderKey`): oscillators (sine/square/soft-saw/triangle), filtered seeded noise, envelopes, sequencing, pads, loop crossfade (`Loopify`). 35 SFX + 2 ambience loops + 2 music loops = 39 `AudioClip`s at 22,050 Hz mono, ~0.26 s startup.
2. **Playback**: one-shot SFX source (per-key and global rate limits), looped ambience (wind at Local, ops-room hum at strategic tiers) and music (calm ↔ tension) crossfaded every frame; master via `AudioListener.volume`, category volumes on sources; PlayerPrefs persistence.
3. **Event detection**: polls the sim log + cheap state deltas (building counts, site states, raider HP table, command level, outcome) every 0.15 s; never mutates sim.
4. **Self-test**: `AudioDirector.SelfTest()` renders every key and checks finite/non-silent/peak bounds; asserted by the gameplay bridge (`H4.audio-selftest`, 39 clips, `bad=[]`).

## 8. Test pyramid

| Layer | Location | Runs via | Scope |
| --- | --- | --- | --- |
| Core | `Tools/LocalPreview/CoreTests.cs` | `run_core_tests.ps1` (csc) | 149 checks: balance, content parity, RNG tags, worldgen, golden hash, range bounds |
| Sim | `Tools/LocalPreview/SimTests.cs` | `run_sim_tests.ps1` (csc) | 203 checks (A1–A48) + bots MVP/IDLE/SIM/REGIONAL (full ~110 s; `--fast` skips long bots) |
| Bridge | `Assets/Editor/RecoveryGameplayTests.cs` | Unity `RunAll` (batch) | Camera bands/fits/locks, HUD/controller bridge, AI advisor plan+execute, autopilot determinism, audio self-test |
| Live smoke | Player CLI `--autoplay=45 --audiolog=1` | PowerShell | Real frame loop, autopilot, HUD, audio event detection, zero exceptions |
| Visual QA | `Tools/LocalPreview/capture.ps1` + `Docs/previews/` | Player `--shot` | 40+ D3D11 captures across tiers and screens; zero exceptions |
| Browser smoke | GitHub Pages WebGL build | browser console | `boot ok`, `world ready`, `gameplay ready`; interactive title/AI XO verified |

## 9. Build & hosting

- **Windows**: `RecoveryProjectBuilder.BuildWindows` → `Build/RecoveryTide.exe` (~102 MB, D3D11 forced, 1400×900 windowed default). `RunAll` runs Core + Sim + bridge, then this build.
- **WebGL**: `RecoveryProjectBuilder.BuildWebGL` (`-buildTarget WebGL`) → `Build/WebGL/` (~45 MB uncompressed, 17 files). Deployed to the `gh-pages` branch, served at `https://cpyatescy-cmd.github.io/recovery-tide/`.
- **Release**: Windows build zipped with README/LICENSE and uploaded as a GitHub Release asset.

## 10. Known deviations & future work

- The full-campaign bot (`NationalBot` / `GlobalBot`, GDD §15.5) is not implemented; national/continental/global layers are verified through headless A42–A48 fixtures, Command Scenarios and the in-game HUD, not by an end-to-end bot victory run.
- Command Scenarios for Continental/Global use accelerated fixture states (flagged in logs; Continental uses the forced-tier preview when the sim is at L1).
- ElevenLabs voices/music are not used; audio is fully procedural (no external assets).
- Landing-page copy in the WebGL template says ~45 MB first load; the build is uncompressed for static hosting.
