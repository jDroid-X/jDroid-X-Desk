---
trigger: always_on
description: Engineering guardrails for jDroid-X-Desk (independent server.js lifecycle, low-latency frame backpressure, DPI/pixel input sync, FIFO keyboard ordering, and safe HTTP probes).
---

# jDroid-X-Desk Engineering Rules (`jDroid-X-Desk_rules`)

1. **Independent App Lifecycle (No Internal `server.js` Daemons):** Never run `server.js` (port `7700`) as an Antigravity-managed background task (`IsDaemon: true`). Let `jDroid-X-Desk.exe` / `Launch-Desk.bat` manage `server.js` independently so fresh-start bugs are never masked. Any temporary test process spawned during verification must be terminated in a `finally` block immediately after the test completes.
2. **Pre-Build Process Check:** Never run `compile_native.bat` while `jDroid-X-Desk.exe` is running. Verify `Get-Process jDroid-X-Desk` is empty before overwriting `jDroid-X-Desk.exe`.
3. **1-In-Flight Frame Backpressure:** Never queue unbounded `ThreadPool` `POST /api/relay/push_bin` calls; enforce `isCloudFramePushing` (1 frame in flight) and clamp cloud frames (`https://...`) to `<= 1280px` / `Quality 45L`.
4. **Render & Input Scaling Parity:** Default `SmartFitMode` and `RemoteCanvas_Paint` must use the identical aspect-ratio formula as `MapCanvasToRemote`, and every mouse/wheel event must carry `frameW` and `frameH` (matching `img.naturalWidth`/`Height` in HTML mode).
5. **FIFO Input & Key Deduplication:** Never spawn racing `ThreadPool` `Sleep` threads for key-up events; dispatch `down`/`up` sequentially with a `25ms` same-key dedup guard.
6. **Hard-Timeout Probes:** Never probe `/api/relay/stream_bin/*` without a byte/time cap, and always use `curl.exe --max-time 3` instead of unbounded PowerShell `Invoke-WebRequest`.
7. **Zero-Cache Auto-Update:** Query GitHub Contents API (`Accept: application/vnd.github.v3.raw`) before `raw.githubusercontent.com` and validate `exeSize` + `sha256` against `AssemblyInfo.cs`.
8. **3-Tier Master Hierarchy & Feature Matrix Rule (`Web ⊂ Mini ⊂ Desk`):**
   - **Full Desk (`Desk`)** is the master application (Windows/Mac installable, multi-device). **All new features and fixes are built in Full Desk first** via shared OOPS/MVC and propagated downward.
   - **Mini Desk (`Mini`)** is a strict subset of Full Desk, inheriting all Web functions plus selected Full Desk features strictly controlled by the **Feature Matrix tickboxes in Full Desk → Settings Studio**.
   - **Web Desk (`Web`)** is a strict subset of Mini Desk, inheriting basic functions strictly controlled by the same **Feature Matrix tickboxes**.
   - **Subset Cascade Invariant:** Ticking `Web` auto-ticks `Mini` & `Desk`; ticking `Mini` auto-ticks `Desk`; unticking `Desk` auto-unticks `Mini` & `Web`; unticking `Mini` auto-unticks `Web`. SSOT: `config/tier-features-registry.json`.
