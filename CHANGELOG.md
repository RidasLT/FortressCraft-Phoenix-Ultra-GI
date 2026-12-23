# Changelog · Phoenix Ultra GI / Advanced Graphics Control Center

Every version found in the project archive, newest first. It was reconstructed on 2026-12-23 from release packages, test reports, source folders and handoff notes.

**How to read the status**

| Status | Meaning |
|---|---|
| **Stable** | Tested in the game and approved by the project owner |
| **In-game (partial)** | Run in the game, but only the listed points were confirmed |
| **Offline only** | Automated tests and calculations only. No recorded in-game test |

There are two mods, and they share one number range:

- **Control Center** (`InferSSD.PhoenixReflections`): the graphics menu. From 0.3.4 it also contains the experimental global illumination (GI).
- **Standalone GI** (`InferSSD.PhoenixUltraGI`): early GI research builds 0.3.0-observer and 0.5.0–0.6.5. Retired and replaced by 0.3.4 and later. The higher number does not mean a newer version.

"Performance" is listed only where the records contain a measurement. Calendar dates are given where the records state them.

# Control Center

## 0.3.17 · 2026-12-23 · Experimental · Offline only

**In-game appearance, 4K performance, clipboard use and menu layout are not verified.**

- **New · Natural Vision** (in Eye Adaptation, OFF by default): in the dark, dark surfaces gradually lose some colour and look slightly cooler; coming back to light gives a short washed-out look. Bright lamps and glowing crystals keep their colour. Controls: Dark Desaturation 40 %, Dark Color Shift 10 %, Light Recovery Glare 20 %.
- **New · Share Settings:** copy a code with all graphics settings, only GI, or only Eye Adaptation and Natural Vision. Import has validation, preview, all-or-nothing apply and Undo Last Import. It works offline.
- **Improved:** Live Tuning can also adjust the four Natural Vision values.
- **Fixed:** after a failed settings save, the next save could report success without writing (found and fixed before packaging).
- **Performance:** 2.5–13 µs of GPU time for one colour table update, only while adapting (RTX 4090, offline).
- **Known limitations:** Natural Vision needs Eye Adaptation. Very faint coloured glow in the dark loses some colour. Codes that contain GI apply only in local single-player.
- **Checks:** 248/248 vision and exposure, 62/62 sharing, all GI regression suites.

## 0.3.16 · 2026-12-23 · Experimental · Offline only

- **Improved:** returning from darkness to daylight. The picture can be at most 2 EV too bright (before: up to 8.7 EV on a sudden exit at 100 % / 4 EV).
- **Fixed:** exposure jumps when crossing room borders.
- **Fixed in part:** a rare dark flash is shortened from about 3 s to about 0.1 s. What triggers it is still unknown.
- **Known limitations:** the protection works only while Eye Adaptation is ON.
- **Owner feedback:** lighting and eye adaptation look better than the original game. No detailed in-game test is recorded.

## 0.3.15 · 2026-12-23 · Experimental · In-game (partial)

- **Fixed:** Live Tuning was cancelled when the game window lost focus.
- **Improved:** the NumPad / emergency stop also works with another game window open (not yet confirmed in the game).
- **Confirmed in the game:** Eye Adaptation adapts in both directions without oscillation; Live Tuning continues while the game is in the background.
- **Performance, read in the game (not a controlled benchmark):** GI about 1.5–2 ms at 4K with 8 rays and 50 % resolution. Whole GPU frame about 9 ms at those settings and about 17.5 ms at 128 rays and 100 % resolution.
- **Known limitations:** exposure jumps at room borders, one unexplained dark flash (see 0.3.16).

## 0.3.14 · 2026-12-23 · Experimental · In-game (partial)

- **New · Eye Adaptation** (OFF by default): the game's own HDRP automatic exposure adapts to dark places. Defaults 50 % strength, 2 EV boost, 3 s to dark, 1 s to light.
- **New · Live Tuning** (OFF by default, never saved): lets a local tool adjust listed graphics values during a test. NumPad / stops it and restores the values.
- **Confirmed in the game:** the mod loads without errors.
- **Known limitations:** Live Tuning stopped when switching windows (fixed in 0.3.15).

## 0.3.13 · 2026-12-23 · Experimental · Offline only

- **Fixed:** light underground looked too even in 0.3.12. GI Softness now keeps the natural fall-off of light at edges and corners.
- **Fixed:** GI Stability no longer slows light transport or extinguishes faint distant light. It now affects only the display.
- **Known limitations:** Softness at 100 % lifts the fall-off next to a light by about 9–12 %. Stability at 100 % can delay the display by up to about 0.84 s.

## 0.3.12 · 2026-12-23 · Experimental · In-game (partial)

- **New:** GI Softness, GI Stability and a Surface smoothness diagnostic view.
- **Changed:** GI View moved to Diagnostics and is no longer saved, so every session starts with the normal picture.
- **Known limitations:** the owner found underground light too uniform (fixed in 0.3.13). GPU memory rose from 190.3 to 238.3 MiB at 4K and 100 % GI resolution.

## 0.3.11 · 2026-12-23 · Experimental · In-game (partial)

- **Fixed:** GI no longer pauses when the game lowers its dynamic resolution to 95 % or 85 %.
- **New:** log lines for the GI area and for the reason a menu closes.
- **Confirmed from the owner's log:** dynamic resolution 0.85–1.00 without GI pauses; the menu opened and closed 25 times without exceptions.

## 0.3.10 · 2026-12-23 · Experimental · In-game (partial)

- **New:** GI Quality 8 / 12 / 24 / 48 / 64 / 128 rays (before 4 / 8 / 12), GI Resolution 50 / 75 / 100 %, short tooltips and more diagnostics.
- **Performance (offline):** noise falls from 15.55 % at 8 rays to 11.14 % at 12. At 128 rays, light gathering took about 16 ms in a dense synthetic scene.
- **Known limitations:** GI paused in the game whenever dynamic resolution dropped (23 pauses in the owner's log; fixed in 0.3.11). Large round patches come from the 1 m block grid and remain.

## 0.3.9 · 2026-12-23 · Experimental · In-game (partial)

- **Fixed:** large red patches near the flying robot. Lights very close to a wall were counted far too strongly.
- **Improved:** smoother reconstruction of light, no missing pixels at shallow angles, up to 64 lights (before 32) without flicker in the selection.
- **Confirmed in the game:** coloured robot light is visible.
- **Known limitations:** large round patches remain. GI cost rose in the hardest synthetic case.

## 0.3.8 · 2026-12-23 · Experimental · In-game (partial)

- **Fixed:** GI sunlight no longer disappears because the player is inside a room. Walls and roofs still block it.
- **Improved:** surface colours come from the game's own rendering data; larger storage range for light; rectangular lights are included.
- **New:** Direct and Albedo diagnostic views.
- **Known limitations:** the owner reported red patches near the robot, an uneven GI Intensity response and unstable lighting (addressed in 0.3.9). Glowing blocks and sky light are not light sources.

## 0.3.7 · 2026-12-23 · Experimental · In-game (partial)

- **Replaced:** the whole GI system. Light is now calculated in the world from the game's lights, with several bounces, instead of from the camera picture.
- **Fixed:** wrong blue tint of bounced light.
- **Known limitations:** the owner saw no visible improvement. Analysis: dark rock reflects only about 3–5 % of the light, so correct bounce light is faint there.

## 0.3.6 · 2026-12-23 · Experimental · In-game: failed

- **New:** a second light bounce and longer memory for light outside the view.
- **Improved:** precision for dark surfaces; block variants use their own textures.
- **Known limitations:** almost no visible indirect light, and a blue tint. Replaced by 0.3.7.

## 0.3.5 · 2026-12-23 · Experimental · In-game (partial)

- **Improved:** GI reconstruction and rejection of wrong light samples, shorter light trails, separate diagnostics.
- **Known limitations:** the effect in the final picture was very small. The source of the colour tint was not found in this version.

## 0.3.4 · 2026-12-23 · Experimental · In-game (partial)

- **New:** first Control Center with built-in GI, in its own menu category, OFF by default. Intensity, Trace Distance, Quality and diagnostic views.
- **Confirmed in the game:** GI adds light to the normal picture.
- **Known limitations:** grain and a colour tint were visible.

## 0.3.3 · 2026-12-22, promoted 2026-12-23 · **Stable** · Public Steam Workshop version

- **Fixed:** Spot Lights highlight softness and level now work together in the right order, and leftover highlights are suppressed while Spotlight Specular is OFF.
- **Contains:** the controls kept in 0.3.2. No GI.
- **Known limitations:** the exact cause of the visual difference reported by the owner was not isolated.
- **Correction:** the package's own notes also list colour filter, shadows / midtones / highlights, vignette, motion blur and lens distortion. Those controls had already been removed in 0.3.1 and 0.3.2 and are not in 0.3.3.

## 0.3.2 · Testing · In-game (partial)

- **New:** Fog density 0–200 %, and fog colour with preview.
- **Removed:** colour filter, shadow brightness, shadow colours and zones, micro shadows, motion blur. The Fog switch is replaced by 0 % density.
- **Improved:** older settings are carried over automatically.
- **Known limitations:** the owner reported a Spot Lights regression (addressed in 0.3.3).

## 0.3.1 · Testing · Offline only

- **New:** original value marker on every slider, reset arrow for every setting, Shadows page (sun softness and contact shadows).
- **Removed:** midtones and highlights colours, mean free path, maximum fog distance, vignette, lens distortion and grain type.
- **Known limitations:** no in-game test of its own is recorded.

## 0.3.0 · Testing · In-game (partial)

- **New:** the Graphics pages: Colors, Lighting, Atmosphere and Post Processing.
- **Confirmed from the log:** spotlight level and softness values reach the game and are restored. The package notes themselves record offline tests only.

## 0.2.5 · Testing · Offline only

- **New:** separate Point and Spot highlight controls, highlight strength in floor reflections, a Diagnostics page.
- **Known limitations:** unverified in the game.

## 0.2.4 · Testing · Offline only · Change notes missing

- No written change notes were found. The source adds highlight **intensity** control for lights on top of 0.2.3.

## 0.2.3 · Testing · Offline only

- **Improved:** the menu shows six rows instead of three, with smaller gaps and text. Graphics code unchanged.

## 0.2.2 · 2026-12-22 · Testing · In-game (partial)

- **New:** Spotlight highlight softness.
- **Confirmed by the owner:** the softness effect is visible.
- **Known limitations:** small white reflections did not respond separately.

## 0.2.1 · Testing · Offline only

- **New:** Spotlight specular switch and Floor roughness filter.

## 0.2.0 extra-compact, 0.2.0 compact · Testing · In-game (menu only)

- **Improved:** two smaller menu layouts. The menu can be dragged and scrolled.

## 0.2.0 · Testing · In-game (partial)

- **New:** the first real Control Center menu in the game's style, with saved settings.
- **Replaced:** the simple 0.1.0 menu.
- **Confirmed from the log:** the controls work.

## 0.1.0 · 2026-12-22 · First version · In-game (partial)

- **New:** floor reflections, floor intensity, direct specular, screen space reflections, Restore Game Defaults. Menu key NumPad /.
- **Confirmed by the owner:** lowering Floor intensity weakens floor reflections; values are restored when leaving the world.
- **Known limitations:** screen space reflections could not be controlled in the tested scene.

# Standalone GI research builds (retired)

Not intended for players.

| Version | What it did | Result |
|---|---|---|
| 0.6.5 | Corrected light dilution in the voxel filter; temporary menu on Insert | Offline only |
| 0.6.4 | Fixed 0.6.3 clearing light before reading it | In-game (partial): light data present, no visible difference |
| 0.6.3 | GPU counters, on-screen status, texture error fixed | Offline only. **Do not use** (see 0.6.4) |
| 0.6.2 | First GI prototype: 128³ voxel window, one bounce | In-game: no visible difference, one Unity error |
| 0.6.1 | Test of reading HDRP depth, normal and colour buffers | In-game: passed |
| 0.6.0 | Visible test marker drawn only when the player sees the world | In-game: passed |
| 0.5.4 | Direct test marker | In-game (partial): no marker visible |
| 0.5.3 | Buffer diagnostics | In-game (partial): diagnostics passed |
| 0.5.2 | Visible probe | In-game: marker not shown |
| 0.5.1 | Silent diagnostics | In-game: passed |
| 0.5.0 | First HDRP custom pass probe | In-game (partial) |
| 0.3.0-observer | Observer only, no rendering | In-game (partial): loading and camera detection confirmed |

# Missing history

- **0.2.4:** no change notes; the entry above comes from comparing source files.
- **0.4.x:** no package with this number exists. "Stage 0.4" was the in-game test of 0.3.0-observer.
- **0.1.0–0.3.1 and 0.5.0–0.6.5:** the package changelogs contain only archive notes. These entries come from test reports and status files.
- **0.2.1, 0.2.3–0.2.5 and 0.3.1:** no in-game result was found for these exact versions.
- The project had no version control during development, so individual code changes cannot be dated.
