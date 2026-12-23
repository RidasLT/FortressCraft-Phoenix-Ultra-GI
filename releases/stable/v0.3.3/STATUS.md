# Stable · owner tested · published on Steam Workshop

- **Version:** Control Center 0.3.3, `InferSSD.PhoenixReflections`. Public name: **Advanced Graphics Control Center**.
- **Owner verification:** the owner tested this package in game and approved its first public Steam Workshop release (2026-12-23). The agent did not run a separate live test.
- **Promotion:** copied from `releases/testing/v0.3.3/`. ZIP SHA-256 `0942B54D626DF24AB985D90317165CE07E4E415F4669BF723D297BB74B930AEC` is identical in both places. `SHA256SUMS.txt` is a byte-identical copy.
- **Source and staging:** `AstraF11/SpotRepair/src` and `AstraF11/SpotRepair/stage` (Codex Astra). Offline evidence: `AstraF11/SpotRepair/run.txt`, `TYRIMAS-LT.md`.

## Steam Workshop

| Field | Value |
|---|---|
| WorkshopFileId | **3861377380** (keep for every future update; stored in `tools/WorkshopPublish/ControlCenter/WorkshopFileId.config`) |
| URL | https://steamcommunity.com/sharedfiles/filedetails/?id=3861377380 |
| App | 1038080 (FortressCraft Phoenix) |
| Visibility | Public, confirmed by the anonymous Steam Web API (visibility=0, result=1) and an HTTP 200 page |
| Tags | Graphics, Interface |
| Published | 2026-12-23 00:10:41 UTC, `k_EResultOK`, no Workshop agreement flag |
| Content size | 98,076 bytes (remote equals staged) |
| Cover | `docs/design/Workshop-Cover.jpg`, 1024×1024, 742,396 bytes, SHA-256 `F5E70C38D64B672A62C6CDA4CC940A4DBAB8315306F70CC75C9F1D44F193E3BA`; the downloaded Steam preview has the same hash |

Workshop payload (`build/workshop/ControlCenter-v0.3.3/InferSSD.PhoenixReflections/1/`):

| File | SHA-256 | Relation to this ZIP |
|---|---|---|
| plugin_InferSSD.PhoenixReflections.dll | `CD64CA4955117413547CD560D1624299DD027348DAB9BA437FD257A1C0A8FC01` | identical to the tested DLL |
| mod.config | `D5FCBAE955DBC92DBE9C78EEBCE7CB81412786015D6D6AA401A9247C3ED10B25` | Workshop manifest: same Id and Version 1; release name, description, change note, Public. The local ZIP keeps the tested manifest (`96AA8560…586D`). |

## Known limitations

- The Diagnostics page is read-only status text. It is part of the tested DLL and was kept, because removing it would need a rebuild and a new live test.
- SSR can be unavailable in some scenes. Effects depend on the game's HDRP volumes.
- The subscriber download was not hashed and a subscriber load test was not run. Only one copy of the mod ID should be installed: remove any local copy before subscribing.
- No GI, experimental shader bundle or GI diagnostics are included (this is the Control Center line, not `InferSSD.PhoenixUltraGI`).

Evidence: `logs/2026-12-23-workshop-cc-033/` (local, private).
