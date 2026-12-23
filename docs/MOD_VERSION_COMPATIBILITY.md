# Keeping the mod compatible with new game versions

Guidance for future maintenance. Nothing here is implemented by this document, and the current mods do not use Harmony.

## Tested game version

| Item | Value |
|---|---|
| Game | FortressCraft Phoenix 1.00d (Early Access) |
| Engine | Unity 6000.2.7f2, HDRP 17.2, D3D12 |
| `Assembly-CSharp.dll` SHA-256 | `8BFB8D05EEDBAC32748D5A920D041D3823595D2B34FCB74EE8523983924A976E` |
| HDRP runtime DLL SHA-256 | `C25AAFFCC126FC9D3119E9E24338562A62BFCB4786D135B30CB15CEC0B527E00` |

Any other game version is unverified until the steps below are done.

## Where the mod depends on the game

| Dependency | Used for | If it changes |
|---|---|---|
| `FortressCraftMod` loader | Loading and registration | The mod does not load |
| Game classes (`SunControl`, `CamDetail`, `WorldFrustrum`, `TerrainData`, `PhoenixInput`) | Sun, rooms, blocks, keyboard | Build error or missing method at run time |
| HDRP private member `m_HistogramBuffer` | Natural Vision | Natural Vision is not offered; the log says `natural vision unavailable` |
| HDRP private exposure history | Exposure protection | The log says `eye adaptation guard unavailable` |
| HDRP light data layout | Highlight controls | Checked by the mod before use |
| HDRP `ColorCurves`, `ShadowsMidtonesHighlights`, volume stack | Colour effects | Wrong or missing effect |
| Compiled GI shader bundle | GI | The bundle must be rebuilt for a new Unity version |

## 1. Keep a snapshot of the game assemblies

- Before a game update, copy `FortressCraftPhoenix_Data/Managed` to a local folder named after the game version.
- Save the SHA-256 of every file next to it.
- Keep snapshots **only on the local computer**. They belong to the game's owner and must never be committed, packaged or uploaded.

## 2. Compare game versions

1. Compare the hashes. If `Assembly-CSharp.dll` and the HDRP DLLs are identical, the code dependencies did not change.
2. If they differ, decompile both versions locally and compare the classes in the table above first.
3. Check names, signatures, field types and also **behaviour**: units, order of calls, and when a value is written.
4. Build the mod against the new assemblies. A clean build does not prove that private members still exist.

## 3. Choose the access method

Use the first one that works:

1. **Public API** of the game, Unity or HDRP.
2. **Runtime reflection** for private members. Check that the member exists and has the expected type. If not, switch off that one feature and write a log line.
3. **Harmony patches** only when a method's behaviour must change and no other way exists. This project requires a documented reason and a review first. Prefer prefix or postfix patches to transpilers.

## 4. If IL must be changed

- Search for a **pattern** of instructions (opcode plus the called method or field), never for a fixed instruction position. Positions move with every build of the game.
- Require exactly one match. With none or several, do not patch, and write a log line.
- Keep the patch small, and test it against every supported snapshot.

## 5. Verify every supported game version

| Step | Pass when |
|---|---|
| Build against that version's assemblies | 0 errors, 0 warnings |
| Offline tests | All pass |
| Existence check of every reflected member | All found with the expected type |
| Loading in the game | Registration line in `Player.log`, no exceptions |
| Each feature OFF | The picture equals the original game |
| Each feature ON | Checked by a person in the game |

Record the game version, the DLL hashes, the mod version and the result in a table. Do not call a combination supported before the in-game steps pass.

## 6. Settings and sharing codes

- A new settings list needs a new settings schema number. See `ShareCode.Schema`.
- Accept codes from an older schema only after its meaning has been checked.
- Older mod versions reject unknown keys, so new features should use their own settings file.
