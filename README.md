# Recovery Tide: Logistics Command

**A single-player, deterministic 3D isometric recovery-logistics RTS — from one squad and a truck to continental and global command — with an in-game AI XO that advises, explains itself and can play alongside you.**

> Built from scratch for the **Starfield Labs Ultimate AI Game Hackathon (2026–27)**. Original work: no GTA or third-party game IP, no external art, audio, fonts or models. Every mesh, UI panel and sound is generated procedurally at runtime.

---

## ▶ Play now

| | |
| --- | --- |
| **Browser (no install)** | **https://cpyatescy-cmd.github.io/recovery-tide/** — Unity WebGL2 build, desktop browser with mouse recommended |
| **Windows x64 download** | **[Releases → recovery-tide-win64.zip](https://github.com/cpyatescy-cmd/recovery-tide/releases/latest)** — extract anywhere and run `RecoveryTide.exe` (no installer, offline) |
| **Controls card** | Press **F1** in-game, or see [Controls](#controls) below |
| **Game design / architecture** | [ARCHITECTURE.md](ARCHITECTURE.md) · [Docs/QA_EVIDENCE.md](Docs/QA_EVIDENCE.md) · [Docs/SCENARIOS.md](Docs/SCENARIOS.md) |

**A judge's 5-minute path:**
1. Open the browser build or launch `RecoveryTide.exe` → **title screen** with the live **AI XO briefing** on the right.
2. **START CAMPAIGN** → assistant **COACH** card walks through the first objectives; red **AI XO (F2)** panel shows ranked recommendations with reasons and **EXECUTE** buttons.
3. Press **EXECUTE** on *Build Command Post* (or press `B` and place it yourself). Watch engineers build, recover a site, repel the first Directorate raid — with synthesised SFX/ambience/music (toggle and mix in **MENU → SETTINGS**).
4. Toggle **AUTOPILOT** in AI XO to let the heuristic commander run the base, then switch it off and take back control.
5. Back on the title (**MENU → QUIT TO TITLE**), press **COMMAND SCENARIOS → REGIONAL / NATIONAL / CONTINENTAL / GLOBAL** to jump straight to every command tier and its board/drawer.

---

## What is the game?

The tide is going out. You are the Recovery Logistics Commander rebuilding water, power, food, medicine, industry, comms and civil order while the rogue **Vorland Directorate** fights back at every scale of command:

| Tier | View | What you do | How the Directorate hits back |
| --- | --- | --- | --- |
| **Local** (L0) | 96×96 3D diorama of one zone | Build 15 structures + Camp, train 9 unit kinds, recover caches, restore 4 key sites, haul logistics, repel raids, research T1 | Armed raiders: looters, sappers, heavies, siphons |
| **Regional** (L1) | 5-zone cut-earth board | Expeditions, Task Force Operations, convoys with escorts, Zone Autonomy Model (delegated AI zones), hub projects, T2 | Convoy interdiction and ambushes |
| **National** (L2) | 15-zone country board | National Command Post + stockpile, verified freight, cyber teams/counters, RRG strikes, recon flight, 8 projects, T3 | Cyber attacks: spoofed orders, skims, blackouts, disinformation |
| **Continental** (L3) | 3-country plate board | Country packages, coalition projects (airlift/deterrence/relief), joint task forces, T4 | Blockades, proxy offensives, coups |
| **Global** (L4) | Orbital-style globe | Global Reserve & Lift, JTF offensives, Operation Still Water, deterrence/capacity/GRI, global projects, T5 | 7 global attack kinds incl. orbital disruption and WMD ultimatums |

The campaign spans **135 zones / 27 regions / 9 countries / 3 continents** with one continuous orthographic/perspective camera (`d = 2 … 2000`) that zooms seamlessly from unit close-up → tactical → zone overview → regional → national → continental → globe.

Every fighting unit and raider is a readable low-poly **person** (engineers in hi-vis vests and hard hats, an olive security fireteam with rifles, white-coated medics with a stretcher, crimson-armband raiders and sappers). Combat is visible: every shot spawns an animated **tracer round** with muzzle flash and impact sparks — yellow for friendly rifles, orange shells from Defence Towers, crimson return fire from raiders.

### The AI XO (in-game AI, 100% offline)

Press **F2** (or open it from the title / pause menu):

- **Explainable advisor** — every 0.6 s the advisor reads the live deterministic simulation and ranks the top next-best actions across defence, build, research, site recovery/restoration, hauling, training, regional task forces, cyber counters, global counter-cards and tier combines. Each card shows a confidence score, the concrete target, *why* it matters and an **EXECUTE** button that issues the action through the same validated command API a human uses (refusals are reported safely).
- **Wargame forecast** — next raid wave ETA and composition warning, current defence strength/ammo, combine readiness with the blocking reason, GRI/capacity/deterrence status.
- **Autopilot** — the heuristic commander policy (the same bot that passes the headless `SIM BOT` / `REGIONAL BOT` tests) steps every 40 ticks, answers local event modals with the default option and plays the local + regional loop hands-off. Toggle it off at any time; manual orders still work. The title screen's **WATCH AI COMMAND DEMO** runs it live.
- The AI lives entirely in C# inside the build (`AiAdvisor.cs`, `GameController.Autopilot`, `DemoBot.cs`/`DemoRegionalBot.cs`). No network calls, no API keys, no hidden state — judge it offline, forever.

### Procedural audio (no files)

`AudioDirector.cs` synthesises **39 clips at startup in ~0.26 s** from seeded oscillators/noise: 35 SFX (UI ticks/confirm/deny, build, recover/restore, haul, rifle/MG/autocannon/tower/heli fire, explosions, raid klaxon/repelled/escape, convoy dispatch/horn/arrive, ambush, cyber, global alert, blockade break, strike, tier-up, victory/defeat stings), 2 ambience beds (wind / operations hum) and 2 seamless music loops (calm management / tension). Events are detected from the deterministic sim log + cheap state deltas; a self-test verifies every clip is finite and non-silent. Volumes (Master / SFX / Music / Ambience), mute, HUD size and coach-hint toggle live in **title → SETTINGS** and **MENU → SETTINGS**, persisted via PlayerPrefs.

---

## Controls

| Input | Action |
| --- | --- |
| **LMB** | Select unit/building/site (Shift adds/toggles) |
| **RMB** | Context order: attack raider, recover site, restore key site, haul cache, deliver, repair, move |
| **B / L / U / T / K / J / V / I / O / H** | Build · Logistics · Units · Tech · Region · Nation · Globe · Intel · Objectives · Log drawers |
| **F2** | AI XO panel (advisor, forecast, autopilot) |
| **F1** | Controls & shortcuts overlay |
| **Space / Tab** | Pause / cycle speed 1× · 2× · 4× |
| **W A S D / arrows** | Pan camera (Shift faster) |
| **Mouse wheel / [ ]** | Zoom out / in (continuous across all five tiers) |
| **Q / E**, **R / F** | Orbit yaw / tilt pitch |
| **RMB drag / Middle drag** | Orbit / grab-pan |
| **P**, **Home**, **C** | Ortho ↔ perspective, reset view, centre selection |
| **X**, **Ctrl+1–9 / 1–9** | Stop selected, assign / recall control groups |
| **Esc** | Cancel build → deselect → close AI XO / drawer → pause menu (with Settings, Restart, Quit to Title) |
| **Enter** (title) | Start campaign |

---

## How AI was used (required ledger)

### In the pipeline (how the game was built)

| Tool / model | What it did |
| --- | --- |
| **OpenCode** (agent harness) + studio workflow (`@game-studio` roles) | Orchestrated design → architecture → implementation → QA passes; kept the GDD, tech spec, task board and QA log as the single source of truth |
| **DeepSeek V4.1 Flash** (this build session) | Wrote the Unity/C# implementation, refactors, tests, build/capture scripts and docs across all phases under human direction |
| **Claude Code / Claude models** (earlier sessions) | Wrote large parts of the C# Core/Sim simulation, HUD, strategy layer, 3D model library and tests across the earlier build sessions |
| **Gemini / OpenAI Codex / Antigravity** (hackathon-listed tools, used selectively) | Early scaffolding, design/architecture drafting and review passes |
| **Python 3 + Pillow / NumPy** (offline tooling, not shipped in the game) | Capture cropping/upscaling for visual QA, submission cover/deck/video asset preparation |
| **Unity 6 `6000.7.1f1` + URP 17.7** | Engine, rendering, Windows x64 + WebGL2 builds |
| **Headless C# compiler harness (`csc`)** | Fast deterministic Core/Sim test and bot runs without the editor |

**Reused earlier tools / work (disclosed):** the studio agent roles, design-doc conventions and local test/capture helper scripts are our own earlier tooling, adapted for this project. The game itself (design, code, tests, docs, assets) was created new for this hackathon starting 18 December 2026. No third-party art, audio, fonts, models, code libraries or APIs are included beyond the Unity engine and its built-in/URP packages. No generative image/voice assets are shipped: every visual and sound is procedural code in this repository.

### In the game

- **AI XO advisor / autopilot / wargame forecast** (described above) — the headline use of AI inside gameplay.
- **Deterministic commander bots** (headless tests + in-game autopilot): local MVP policy, idle policy, regional policy (combines a region, runs convoys, escorts, auto-supply, T2 research and ZAM postures).
- **Simulation directors**: raid director, regional interdiction, national cyber-ops director, global rogue-ops director — stateful adversarial AI opponents.

---

## How to run from source

Requirements: **Unity 6 (`6000.7.1f1`)** with Windows Build Support (and WebGL Build Support for the browser build), plus PowerShell and .NET Framework `csc.exe` for the headless harnesses.

```powershell
# 1. Fast headless deterministic tests (no Unity Editor needed)
powershell -NoProfile -ExecutionPolicy Bypass -File recovery-unity\Tools\LocalPreview\run_core_tests.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File recovery-unity\Tools\LocalPreview\run_sim_tests.ps1 --no-bot --fast   # iterate
powershell -NoProfile -ExecutionPolicy Bypass -File recovery-unity\Tools\LocalPreview\run_sim_tests.ps1 --no-bot         # full (~110 s)

# 2. Full Unity batch: CoreTests + SimTests + gameplay bridge + Windows build
$u = 'C:\Program Files\Unity\Hub\Editor\6000.7.1f1\Editor\Unity.exe'
$proj = '<path-to-repo>'
$p = Start-Process -FilePath $u -ArgumentList ('-batchmode -quit -projectPath "' + $proj + '" -executeMethod RecoveryTide.EditorTools.RecoveryTestRunner.RunAll -logFile "' + $proj + '\Build\unity_tests.log"') -PassThru
$p.WaitForExit(590000)
# success markers: "RECOVERY TIDE TESTS PASSED" and "[RecoveryTide] Build result: Succeeded" → Build/RecoveryTide.exe

# 3. WebGL browser build (→ Build/WebGL)
#    -executeMethod RecoveryTide.EditorTools.RecoveryProjectBuilder.BuildWebGL  with  -buildTarget WebGL

# 4. Windowed smoke / captures (D3D11, 1400x900)
Build\RecoveryTide.exe -force-d3d11 -screen-width 1400 -screen-height 900 -screen-fullscreen 0 -- --autoplay=45 --audiolog=1
Build\RecoveryTide.exe -force-d3d11 -screen-width 1400 -screen-height 900 -screen-fullscreen 0 -- --shot="Docs\previews\h_title.png" --shot-frames=34 --title=1
```

Useful CLI flags (after `--`): `--seed=<int>`, `--demo=<name>`, `--scenario=regional|national|continental|global`, `--title=1|0`, `--autoplay=<real seconds>`, `--audiolog=1`, `--mute=1`, `--audiotest=1`, `--shot=<abs png> --shot-frames=<n>`, `--tab=none`, `--cam=yaw,pitch,d[,fx,fy]`, `--speed=1|2|4`, `--paused=1`, `--save-dir=<dir>`, `--night=1`, `--no-hud`.

**Browser / shareable links:** the WebGL build also accepts the same options as URL query parameters — e.g. `?scenario=global&title=0`, `?autoplay=20&audiolog=1`, `?seed=42`, `?mute=1`. Release packaging: `powershell -File Tools\LocalPreview\package_release.ps1` writes `Build/release/recovery-tide-win64.zip` + SHA-256.
Demos: `tactical`, `closeup`, `overview_secured`, `raid`, `event_modal`, `ai_xo`, `ai_autopilot`, `settings`, `regional_board`, `national_board`, `national_cyber`, `continental_board`, `globe_command`, `globe_wmd`.

See **[Docs/SCENARIOS.md](Docs/SCENARIOS.md)** for what each demo/scenario sets up.

---

## Verification

| Suite | What it covers | Result (final run) |
| --- | --- | --- |
| **CoreTests** (`run_core_tests.ps1`) | Balance tables, content parity, world generation determinism, golden layout hash, draw-order hygiene | **149 / 0** |
| **SimTests** (`run_sim_tests.ps1 --no-bot`) | A1–A48: determinism, save/load digests, local economy/raids/sites/units, regional ZAM/convoys, national cyber/freight, continental/global attacks, WMD, victory/defeat | **203 / 0** |
| **Bots** | `MVP` (Secured ≤ 1500 s, Hub ≤ 1900 s), `IDLE` (Local Collapse by Day 6), `SIM`, `REGIONAL` (combine, 5/5 Secured, 0 overruns) | **all PASS** |
| **Unity gameplay bridge** | Camera band/fits/locks, HUD/controller wiring in the editor batch, AI XO planning + execution, autopilot policy determinism, procedural audio self-test | **19 / 0** |
| **Unity `RunAll`** | Everything above + Windows x64 build | **exit 0 · `RECOVERY TIDE TESTS PASSED`** (118.9 s) |
| **Live autoplay smoke** | Real windowed player, 45 s at 4× with AI autopilot + audio logging | 180.9 sim-s, 8 buildings, 6 units, 91 autopilot steps, **13 tracer rounds**, 132 SFX fires over 8 distinct clips, 0 exceptions |
| **Capture QA** | 42 windowed D3D11 captures across all tiers, title, AI XO, settings, scenarios, combat FX and the rebuilt unit figures | 0 exceptions |

Evidence and command logs: **[Docs/QA_EVIDENCE.md](Docs/QA_EVIDENCE.md)** · previews in **[Docs/previews/](Docs/previews/)**.

---

## Repository layout

```
Assets/
  Scripts/Core/        pure C# (UnityEngine-free): Balance, Rng, CampaignLayout, WorldData, WorldGen, WorldPainter, SaveSchema
  Scripts/Sim/         deterministic fixed-tick simulation: RecoverySim, Economy, SimLocal, SimRegion, SimNational, SimGlobal, SimConvoy, Commands, Queries, SaveIo
  Scripts/Unity/       presentation: Boot, GameController, GameHud (+ GameHudHackathon partial), HudTheme, AiAdvisor, AudioDirector,
                       WorldView, WorldModels* (procedural meshes), StrategicView/StrategicModels, CameraMath/CameraRig, DemoBot/DemoRegionalBot
  Editor/              RecoveryProjectBuilder (Windows + WebGL builds), RecoveryTestRunner, RecoveryGameplayTests (in-editor bridge)
  WebGLTemplates/      RecoveryTide — custom full-window responsive dark loading page for the browser build
  Resources/RTShaders  RecoveryTide/LitTexture + RecoveryTide/VertexLit (URP shaders)
  Scenes/Main.unity    generated scene (Boot + camera + CameraRig + AudioListener)
Tools/LocalPreview/    headless csc harnesses: CoreTests.cs, SimTests.cs, SimBot.cs, SimRegionalBot.cs, run_*.ps1, capture.ps1
Docs/previews/         capture gallery (PNG)
Docs/                  QA_EVIDENCE.md, SCENARIOS.md
ARCHITECTURE.md        system map, determinism rules, test pyramid
```

`Library/`, `Temp/`, `Logs/`, `Build/` are gitignored; the Windows and WebGL binaries are published via GitHub Releases and GitHub Pages.

## Licence

Code and procedural assets: **MIT** — see [LICENSE](LICENSE). Original work created for the Starfield Labs Ultimate AI Game Hackathon 2026–27.
