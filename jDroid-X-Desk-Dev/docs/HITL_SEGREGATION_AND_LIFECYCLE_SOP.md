# jDroid-X-Desk & jDroid-X-DeskBridge — Closed-Loop (Start → End → Start) HITL SOP

## 1. Segregated Architecture Ownership
| Repo / Folder | Responsibility | Key Entrypoints |
| :--- | :--- | :--- |
| `jDroid-X-Desk/jDroid-X-Desk-Dev` | Master Desktop Client (C# WinForms + Native Services) & Local Ingress Gateway (`gateway/` on `:7700`, Native Relay on `:8088`, LAN Discovery on `:8089`) | `compile_native.bat`, `Launch-Desk.bat`, `gateway/server.js`, `gateway/scripts/run-services.ps1` |
| `jDroid-X-Desk/jDroid-X-Desk-Prd` | Clean Production Runtime Mirror (promoted from Dev via `scripts/promote-dev-to-prd.ps1`) | `jDroid-X-Desk.exe`, `gateway/server.js`, `Launch-Desk.bat` |
| `jDroid-X-DeskBridge` | 24/7 Cloudflare Edge Worker (`worker/`), SSOT API Contracts (`contracts/bridge-api-v1.json`), Optional Kaggle/Colab Compute (`kaggle-worker/`), Google Drive Sync (`scripts/sync-to-gdrive.ps1`), Canonical Docs (`docs/`) | `worker/src/index.js`, `contracts/bridge-api-v1.json`, `scripts/sync-to-gdrive.ps1` |

---

## 2. Closed-Loop Stage Sequence (Start → End → Start)

### Stage 1: Contract & Pre-Flight Validation (Start Gate)
- **Check:** Verify `jDroid-X-DeskBridge/contracts/bridge-api-v1.json` endpoints match `worker/src/index.js` and `jDroid-X-Desk-Dev/gateway/services/edge-bridge-client.js`.
- **Check:** Ensure no running `jDroid-X-Desk.exe` process locks the binary (`Get-Process jDroid-X-Desk -ErrorAction SilentlyContinue`).
- **HITL Gate:** Confirm `APP_ENV` (`development` vs `production`) and secrets (`BRIDGE_AUTH_TOKEN`, `HMAC_SECRET`) are loaded in environment/User scope, never committed.

### Stage 2: Native Build & Signing
- **Command:** `.\compile_native.bat` (inside `jDroid-X-Desk-Dev`).
- **Validation:** Auto-bumps `AssemblyInfo.cs` + `version.json`, compiles `Native\*.cs` with embedded resources, signs `jDroid-X-Desk.exe`, and syncs `exeSize` + `sha256` into `version.json`. On compile error, auto-rolls back version.

### Stage 3: Static & Unit Verification
- **Commands:**
  1. `node --check gateway/server.js` and `node --check app.js`
  2. `node gateway/services/edge-bridge-client.test.js`
  3. `node test.js` (inside `jDroid-X-Desk-Dev`)
  4. `npm test` (inside `jDroid-X-DeskBridge/worker`)

### Stage 4: Dev → Prd Promotion
- **Command:** `powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\promote-dev-to-prd.ps1`
- **Validation:** Verifies Dev Authenticode + `version.json` parity, removes any legacy `Prd\DeskBridge`, mirrors clean runtime to `jDroid-X-Desk-Prd`, and re-checks `Prd\gateway\server.js`.

### Stage 5: Live Cold-Boot & E2E Smoke Probe
- **Command:** `.\Launch-Desk.bat` (or `jDroid-X-Desk.exe --mini`), then `.\scripts\verify-e2e-before-push.ps1`.
- **Validation:** Confirms `:8088/api/ping`, `:7700/api/relay/devices`, binary `push_bin -> pull_bin` round-trip, and bounded `stream_bin` header.

### Stage 6: Google Drive Sync (End → Start Persistence)
- **Command:** Run `jDroid-X-DeskBridge\scripts\sync-to-gdrive.ps1 -RunOnce` for:
  - `drive-sync.config.json` (`jDroid-X-DeskBridge`)
  - `drive-sync.dev.config.json` (`jDroid-X-Desk-Dev`)
  - `drive-sync.prd.config.json` (`jDroid-X-Desk-Prd`)
- **Validation:** Generates `SHA256SUMS.txt` in `G:\My Drive\jDroid-X-Desk-Project\<target>` and exits 0.

---

## 3. Scenario-Based Recovery Playbook
- **CS0016 Build Lock:** Kill `jDroid-X-Desk.exe` (`Stop-Process -Name jDroid-X-Desk -Force`), then re-run `compile_native.bat`.
- **Port 7700 / 8088 Conflict:** Run `gateway\scripts\run-services.ps1 -Restart -Silent` to cleanly recycle Node + `cloudflared.exe` + Tray under OS Mutex.
- **Dev / Prd Drift:** Never edit `jDroid-X-Desk-Prd` directly; edit `jDroid-X-Desk-Dev` and run `scripts\promote-dev-to-prd.ps1`.
- **Google Drive Sync Error:** Verify `G:\My Drive` is mounted and signed in as `jdroid.studio@gmail.com`.
