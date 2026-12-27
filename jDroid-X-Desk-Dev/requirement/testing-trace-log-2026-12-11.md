# jDroid-X-Desk: Testing Requirement & Live Trace Monitoring Log (2026-12-11)

**Document Path:** `requirement/testing-trace-log-2026-12-11.md`  
**Build Verified:** `jDroid-X-Desk.exe` v2.5.1.7 (`975,352 bytes`, SHA256 `e60971bc54c9b287c9166b8566a7fa86eef0ad4129eadf608bc38aa1607a88a2`, Authenticode `Valid`)  
**Baselines:** AnyDesk REA (`docs/ANYDESK_EXE_STARTUP_FORENSIC_REA_DOSSIER.md`) & Prime Directive `OBJECTIVE` (`EMR-26`)

---

## 1. Live Trace Monitoring Summary (18:10 -> 18:32)

| Phase / Timestamp | Observed Trace / Log Event | Status | Root Cause & Runtime Resolution |
| :--- | :--- | :--- | :--- |
| **18:10 (Pre-Fix)** | 5x `node.exe server.js` processes; 14s cold-boot (`Enter Main` -> `Application.Run`); 28,716-line `INPUT_POLL` / `REG_SYNC` log storm | **FIXED** | `server.js` now exits cleanly (`process.exit(0)`) on `EADDRINUSE` and bypasses sync `database.json` writes on `/api/relay/*` & `/api/signaling/*`. `SplashScreenForm.cs` reduced to 1.2s non-blocking; `MainForm.InputAndHost.cs` added 2.5s timeout + idle error backoff. |
| **18:26 (Screenshot)** | `[DATABASE READ ERROR]: Expected ',' or '}' after property value in JSON at position 8192` | **FIXED** | `DatabaseContext.cs` `Save()` used non-atomic `File.Copy` (8192-byte chunks). Replaced with atomic `File.Replace` + 3x retry, `FileShare.ReadWrite \| FileShare.Delete` in `Load()`, and 3x retry + `_lastGoodDB` fallback in `models/db-context.js`. |
| **18:28 - 18:32 (Live Activity)** | Zero `[REG_SYNC]` errors; zero `[INPUT_POLL]` errors; zero `[UNCAUGHT]` in `exit_audit.log`; 2x `[STREAM_BIN]` `404` on newly recycled `.trycloudflare.com` quick-tunnel at startup (`18:28:31`) + 1 orphaned quick-tunnel `cloudflared.exe` (`PID 18740`) | **OBSERVED / CLEANED** | Quick-tunnel `cloudflared.exe` (`PID 18740`) from prior force-killed instance terminated; named tunnel (`PID 5432`, `desk.jdroid-x.com`) and active quick tunnel (`PID 10064`) healthy. |

---

## 2. Verified Runtime State (18:32)

- **Native Client:** `jDroid-X-Desk.exe` (`PID 2928`, `--mini`) — Cold-Boot `3s` (`18:28:28` -> `18:28:30` in `debug_trace.log`).
- **Node.js Gateway:** 1x `node.exe server.js` (`PID 10552`, `11.5–13.0 MB` heap).
- **Endpoints (`200 OK`):**
  - `http://127.0.0.1:8088/api/ping` -> `jDroid-X Native Relay ready`
  - `http://127.0.0.1:8088/api/version` -> `v2.5.1.7`, `exeSize: 975352`
  - `http://127.0.0.1:8088/api/discovered-desks` -> `370-328-437` (`192.168.1.12:8088`)
  - `http://127.0.0.1:7700/api/relay/status` -> `ONLINE` (`NodeRelayHub`, `activeDevices: 5`, `cachedFrames: 2`)
  - `https://desk.jdroid-x.com/api/relay/ping` -> `UP` (`port: 7700`)
  - `https://desk.jdroid-x.com/api/relay/devices` -> `3` active devices (`381-422-623`, `636-789-176`, `312-656-072`)

---

## 3. Acceptance Criteria Status
- [x] Single `jDroid-X-Desk.exe` + single `node.exe server.js` (zero duplicate/zombie servers)
- [x] Atomic `database.json` read/write (zero 8192-byte torn-JSON errors)
- [x] Zero uncaught Node.js exceptions in `exit_audit.log` post-fix
- [x] Cold-boot startup `<= 3s` (`EMR-26` / AnyDesk Window-First parity)
- [x] Local (`8088`, `7700`) and Cloud (`desk.jdroid-x.com`) relays returning HTTP `200`
