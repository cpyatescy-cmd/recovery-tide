# QA Evidence — Recovery Tide: Logistics Command (hackathon build)

> Final verification state: 2026-12-20. Every number below was produced by the scripts/commands in this repository; logs live under `Build/` (gitignored) and are summarised here.

## 1. Automated suites

| Suite | Command | Result |
| --- | --- | --- |
| CoreTests | `Tools\LocalPreview\run_core_tests.ps1` (headless csc) | **CORE TESTS PASSED — 149 passed, 0 failed** |
| SimTests (full) | `Tools\LocalPreview\run_sim_tests.ps1 --no-bot` (headless csc) | **SIM CHECKS PASSED (203 passed, 0 failed)** — ~93 s; A1–A48 + R10b |
| Commander bots | inside `run_sim_tests.ps1` (no `--no-bot`) / `RunAll` | **MVP BOT PASSED · IDLE BOT PASSED · SIM BOT PASSED · REGIONAL BOT PASSED** |
| Unity gameplay bridge | `RecoveryTestRunner.RunAll` → `RecoveryGameplayTests.RunAll` | **19 passed, 0 failed** |
| Full Unity batch | `-executeMethod RecoveryTide.EditorTools.RecoveryTestRunner.RunAll` | **exit 0 · 143.8 s (final re-run) · RECOVERY TIDE TESTS PASSED · Build Succeeded 102,350,460 B** → `Build/RecoveryTide.exe` |
| WebGL2 build | `-buildTarget WebGL -executeMethod RecoveryProjectBuilder.BuildWebGL` | **Build Succeeded · 45,125,316 B · 5 files** (`index.html` custom template + `Build/WebGL.*`) |

### Gameplay bridge checks (in-editor batch, EditMode)

Existing 16 checks (camera bands/fits/locks/unlock rules, HUD/controller wiring, content tables) plus three new hackathon checks:

- `H3.ai-advisor-plans-and-executes` — at t=0 the AI XO returns executable advice ("Build Command Post (HQ)"); calling `Execute()` places the HQ via the public sim API; after 30 s of deterministic bot ticks the top recommendation has progressed; forecast + intent non-empty.
- `H4.audio-selftest` — every one of the 39 procedural clip keys renders finite PCM with RMS above threshold and peak ≤ 1.0 (`bad=[]`).
- `H3.autopilot-policy-determinism` — two independent 2,400-tick runs driven by `RegionalBot.LiveStep` + `SimBots.ResolveModals` every 40 ticks produce identical digests.

## 2. Live runtime smoke (windowed D3D11 player, 1400×900)

```
RecoveryTide.exe -force-d3d11 -screen-width 1400 -screen-height 900 -screen-fullscreen 0 -- --autoplay=45 --audiolog=1
```

| Metric | Value |
| --- | --- |
| Real time / sim speed | 45.0 s at 4× |
| Sim time reached | 180.9 sim-s (Day 1, Active, outcome playing, L0) |
| Autopilot policy steps | 91 (local + regional commander bot via public command API) |
| Buildings online / units alive | 8 / 6 |
| Audio clips ready | 39, synthesised in 277 ms |
| SFX fired | 129 one-shots across 8 distinct clips: `build_place`, `build_complete`, `raid_klaxon`, `recover_complete`, `tower_shot`, `rifle_shot`, `raid_repelled`, `explosion_small` |
| Exceptions | **0** |

## 3. Browser (WebGL2) smoke

- Local static server served `Build/WebGL/` from the custom template; Chromium loaded the page.
- Browser console (`info` level): `audio: ready clips=39 synth=95.8ms`, `boot ok`, `title screen open (press START or Enter; --title=0 skips)`, `world ready: zone=0 seed=20261218 … trees=317 props=209 massing=80 entities=22 tris=116589 … build=0.06s`, `camera: … tier=0 lockedTier=1`, `gameplay ready: … paused=1`, **0 console errors, 0 exceptions**.
- Title screen rendered with live AI XO briefing in the canvas. URL query parameters (`?scenario=global&title=0`, `?autoplay=20`, `?mute=1`, `?seed=…`) are parsed on WebGL for shareable links and automated checks.
- Query-parameter autoplay smoke in Chromium: `?autoplay=18&audiolog=1&title=0` → `autoplay done: real=18.4s sim_t=23.3 state=Active outcome=playing L=0 built=2 units=3 autopilotSteps=11 clips=39 fired=2 distinct=1 last=build_place`, 0 errors (WebGL software rendering is slower than the Windows build; autopilot and audio event detection both work in-browser).
- **Deployed live** to GitHub Pages from the `gh-pages` branch: **https://cpyatescy-cmd.github.io/recovery-tide/** — live check returned HTTP 200 (title "Recovery Tide: Logistics Command — play in your browser"); in-browser logs on the live URL: `audio: ready clips=39 synth=92.5ms`, `boot ok`, `boot: args=1 screen=1500x1050 gfx=OpenGLES3`, `title screen open`, `world ready … tris=116589`, `gameplay ready … paused=1`, **0 console errors**. Title screen with live AI XO briefing rendered at 1500×1050 canvas.
- **Windows release**: `recovery-tide-win64.zip` (39,414,712 B, SHA-256 `92D21EE7844136E1E8D45F971A01107121A5A6890FB67D2E5F15EA1778BF2B15`) uploaded to GitHub Release `v1.0.0`; the zip was extracted to a clean temp folder and its `RecoveryTide.exe -- --autoplay=4` ran cleanly (`world ready … build=0.10s`, `autoplay done: real=4.0s sim_t=16.9 built=1 autopilotSteps=9`, exit 0).

## 4. Capture QA (windowed D3D11, `--shot`)

All captures exit 0 with zero log exceptions. Gallery in `Docs/previews/` (40 PNGs):

| Capture | What it shows |
| --- | --- |
| `h_title.png` | Title / command briefing, live AI XO briefing (3 recommendations + forecast), every entry action |
| `h_ai_xo.png` | AI XO panel at t=20 s: *Build Power Plant 84%*, *Recover Water Works 80%*, wave ETA forecast |
| `h_ai_autopilot.png` | AI XO panel + autopilot banner after 180 s of bot play |
| `h_settings.png` | Pause menu + Settings block: Master/SFX/Music/Ambience sliders, mute, HUD size, coach toggle |
| `h_scenario_regional.png` | Command Scenario Regional (L1): combined region, 5/5 Secured, REGION drawer |
| `h_scenario_national.png` | Command Scenario National (L2): country combined, natcap, NATION drawer |
| `h_scenario_continental.png` | Command Scenario Continental board (L3 preview) |
| `h_scenario_global.png` | Command Scenario Global (L4): globe + GLOBE drawer, blockade/coup telegraph |
| `r13_*.png`, `r15_*.png` | Rebuilt 3D model library, fields/bridge rails/FX overlays, raid at the gates |
| `tier_01..04_*.png` | Regional / National / Continental / Global strategic boards |
| `globe_01_command.png`, `globe_02_ultimatum.png` | Global command drawer and WMD ultimatum modal |
| `mvp_01..06_*.png`, `regional_01_board.png`, `national_*.png` | Local MVP slice and strategic drawer captures |

Visual defects fixed during this pass: build-card names no longer truncate (`COMMAND POST (HQ)`, `RECOVERY CENTER`, `NATIONAL COMMAND POST` now shrink to fit); pause/settings panel height trimmed to content; AI XO panel height adapts to 1–3 cards; coach card hidden while AI XO is open; title chip rows fit.

## 5. Determinism & architecture hygiene

- CoreTests `hygiene.*` audit: no `System.Random`, `DateTime`, `Environment.TickCount` or unordered iteration in Core/Sim; `LayoutHash` for the home seed remains `caa20aba3e47e345`; RNG draw-tag audit passes.
- SimTests digest checks: repeat runs identical; save → load at mid-Active, Secured and while a convoy is EnRoute/cyber active reproduces the uninterrupted digest.
- `WorldGen.Decorate` RNG order untouched by the R13–R15 model rebuild (317 trees / 209 props / 80 massing).

## 6. Known limitations (honest scope)

- **Full-campaign bot** (`NationalBot` / `GlobalBot`, single-run L0 → victory) is not implemented. National/continental/global layers are verified by headless fixtures (A42–A48), Command Scenarios and HUD interaction captures. The in-game autopilot covers the local + regional policies.
- **Continental scenario** uses the forced-tier preview camera when the underlying sim is at L1 (logged); Regional/National/Global scenarios are true sim states.
- **WebGL** was verified for boot/title/render/audio init in a desktop Chromium; full-length browser play-through was not benchmarked (frame rate depends on GPU; Windows build is the reference).
- ElevenLabs voice/music not used; all audio procedural.
- The draw-screen title kicker text can clip in extremely narrow portrait viewports (WebGL panel at ~380 px wide); at 1400×900+ reference and landscape it is unaffected.
