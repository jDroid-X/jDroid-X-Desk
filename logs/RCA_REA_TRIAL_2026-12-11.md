# jDroid-X-Desk Fresh-System Trial, RCA & AnyDesk REA Log (2026-12-11)

**Date:** 2026-12-11T18:20:00+05:30  
**Build Tested:** `jDroid-X-Desk.exe` v2.5.1.7 (`962,552 bytes`, PID `7428`)  
**Reference Baselines:**
- `docs/ANYDESK_EXE_STARTUP_FORENSIC_REA_DOSSIER.md` (Window-First <523ms, Tri-Process Isolation, Zero Zombie Daemons)
- Prime Directive `OBJECTIVE` (`EMR-26` 5-Pillar Standard: Cold-Boot `<500ms` / `<=3s`, Local API p95 `<50ms`, Zero Unhandled Exceptions, `<100MB` Node RAM)

---

## 1. Fresh-System Trial Telemetry
- `http://127.0.0.1:8088/api/ping` -> `200 OK` (`jDroid-X Native Relay ready`)
- `http://127.0.0.1:8088/api/version` -> `200 OK` (`2.5.1.7`, `exeSize: 962552`)
- `http://127.0.0.1:8088/api/discovered-desks` -> `200 OK` (1 LAN peer `370-328-437` at `http://192.168.1.12:8088`)
- `https://desk.jdroid-x.com/api/relay/ping` -> `200 OK` (`port: 7700`, `active_devices: 1`)
- `http://127.0.0.1:7700/api/relay/ping` -> `200 OK`

---

## 2. Defects Identified (RCA vs AnyDesk REA & Prime Directive OBJECTIVE)

| ID | Defect | Evidence | Root Cause | Fix Applied |
| :--- | :--- | :--- | :--- | :--- |
| **BUG-01** | **5x Zombie `node.exe server.js` Processes** | `Win32_Process` showed PIDs `1912`, `7828` (both spawned by `jDroid-X-Desk.exe`), plus `13216`, `13200`, `9184`. | `server.js` caught `EADDRINUSE` without `process.exit(0)` and started `setInterval(reconcileAll, 15000)` before port bind succeeded. | Move `setInterval` timers inside `app.listen` callback and call `process.exit(0)` on `EADDRINUSE` for primary `PORT`. |
| **BUG-02** | **Local `127.0.0.1:7700` `REG_SYNC` Timeouts** | `logs/runtime_2026-12-11.log`: `[WARN] [REG_SYNC] http://127.0.0.1:7700 failed: The operation has timed out`. | `server.js` middleware ran synchronous `readDB()` + `writeDB()` on every HTTP response, causing disk I/O contention under high-frequency polling. | Bypass `database.json` traffic logging for high-frequency `/api/relay/`, `/api/signaling/`, `/ping`, and `/api/health` routes. |
| **BUG-03** | **14-Second Cold-Boot Startup** | `debug_trace.log`: `18:10:06` (`Enter Main`) -> `18:10:11` (`After ShowSplash`, 5s) -> `18:10:20` (`Application.Run(miniFormInstance)`, 14s total). | `SplashScreenForm.cs` ran blocking `StartHostServicesSilently` + 8s/3.5s sleep loops before allowing the main/mini window to show. | Reduce `SplashScreenForm` watchdog to `1200ms` and run host service startup asynchronously without blocking the UI thread. |
| **BUG-04** | **`INPUT_POLL` & `REG_SYNC` 502/404/Timeout Log Storm** | `logs/runtime_2026-12-11.log` (28,716 lines) flooded with `[INPUT_POLL]` (`1000ms` timeout / `502`) and `[REG_SYNC]` (`404` on stale `trycloudflare.com`). | `MainForm.InputAndHost.cs` polled `https://desk.jdroid-x.com` every `500ms` when idle with `1000ms` timeout and no error backoff; `RegisterWithColabRelay` logged every dead `trycloudflare.com` URL. | Increase `INPUT_POLL` timeout to `2500ms`, add exponential backoff on idle errors, and suppress dead `trycloudflare.com` warnings when `desk.jdroid-x.com` succeeds. |
| **BUG-05** | **Stale `customDomain` in `database.json`** | `database.json:25` pointed to dead `https://amended-nuts-pipes-axis.trycloudflare.com`. | Quick-tunnel URL persisted into `customDomain`. | Restored `customDomain` to `https://desk.jdroid-x.com`. |
