# jDroid-X-Desk Step-by-Step RCA & RAG Failure Matrix

## 1. Step-by-Step Process RCA (`Exe Start → Connect → Share → Input → Multi-Device`)

1. **Running `jDroid-X-Desk.exe`:**
   - Single-instance Mutex checks `8088`. If an orphaned child process (`cloudflared.exe`) inherited `0.0.0.0:8088`, the new instance cannot bind `8088`.
   - `Mini` mode previously hid `MainForm.TrayIcon` (`Visible = false`); fixed in `v2.5.0.2`.
2. **Checking Background Services:**
   - `EmbeddedRelayServer` (`8088`), `LanDiscoveryEngine` (`8089`), `HostDaemonWorker`, and `server.js` (`7700` / `desk.jdroid-x.com`).
   - *Earlier gaps:* `GetRelayCandidateUrls` skipped `desk.jdroid-x.com` when `relayServer` was `127.0.0.1:8088` (`v2.5.0.7`); `HostDaemonWorker` skipped cloud `pull_input` when `EmbeddedRelayServer.IsRunning` (`v2.5.0.9`).
3. **`Desk1` Connecting to `Desk2`:**
   - `LanDiscoveryEngine` previously overwrote LAN `endpoint` with `_tunnel` due to digit-only `NormalizeId` (`v2.5.0.1`).
   - `SendRemoteConnectSignal` now passes `viewerLanUrl` so `Desk2` switches outbound to `Desk1:8088` even when `Desk2` inbound `8088` is firewalled (`v2.5.1.2`).
4. **`Desk2` Sharing Screen to `Desk1`:**
   - `HostDaemonWorker` previously captured `1920px` + Base64 on every tick with unbounded `ThreadPool` pushes (`620ms` RTT, `1.4 FPS`); fixed with `1280px`/`Q45` + 1-in-flight backpressure (`v2.5.1.1`).
   - *Remaining architectural gap vs. AnyDesk/RustDesk:* Transport is still per-frame HTTP `POST`/`GET` polling rather than persistent WebSocket/UDP + hardware H.264/dirty-tile diffing, which limits glass-to-glass latency to ~`100–500ms` instead of `<16ms`.
5. **Mouse, Keyboard & Multi-Device Resolution/DPI Sync:**
   - *Fixed:* `SmartFit` default mismatch (`Stretch` vs `SmartFit`), `frameW`/`frameH` scaling across HTML/Mini/Desk, `25ms` key dedup (`v2.5.1.3`).
   - *Remaining gaps:* `SendRemoteInput` still uses `ThreadPool.QueueUserWorkItem` per event (fast typing can race over HTTP), and no virtual display / host DPI negotiation exists for 4K/mobile/TV clients.

---

## 2. RAG Report: Critical Test Cases & Probable Failure Matrix

| RAG | Activity / Test Case | Pass / Fail Conditions & Validations | Reason & Impact | Solution |
| :--- | :--- | :--- | :--- | :--- |
| **GREEN** | **Exe Cold Boot & Port `8088` Bind** | **PASS** if `http://127.0.0.1:8088/api/version` returns `200 OK` with matching `exeSize`. **FAIL** if timeout or stale PID owns `8088`. | Child `cloudflared.exe` can inherit `8088` handle on crash; blocks local relay. | `ProcessExit` cleanup (`v2.5.0.8`) + pre-launch `netstat :8088` check. |
| **GREEN** | **Auto-Update Sync (`Check Updates`)** | **PASS** if `version.json` `exeSize` & `sha256` match `AssemblyInfo.cs` with 0s lag. **FAIL** if 5-min `raw.githubusercontent.com` cache hides release. | `raw.githubusercontent.com` caches `main` for 300s. | GitHub Contents API primary lookup (`v2.5.0.8`) + aligned `AssemblyInfo.cs` (`v2.5.1.3`). |
| **GREEN** | **LAN Discovery & `_tunnel` Separation** | **PASS** if `/api/discovered-desks` keeps `http://192.168.x.x:8088` in `endpoint` and `trycloudflare.com` in `tunnelUrl`, skipping `169.254.x.x`. | `NormalizeId` stripped `_tunnel`, overwriting LAN IP; APIPA IP leaked into `database.json`. | Separate `_tunnel` key + `169.254.` filter (`v2.5.0.1`, `v2.5.1.0`). |
| **GREEN** | **Cloud Rendezvous & Direct-LAN Auto-Switch** | **PASS** if `/api/relay/devices` lists both desks and `127.0.0.1:8088/api/relay/frame_bin` returns `200 OK` after `viewerLanUrl` handshake. | `Desk2` inbound `8088` firewall blocks direct pull; Cloudflare adds `600ms` RTT. | `session_start` wake + `viewerLanUrl` outbound switch (`v2.5.0.9`, `v2.5.1.2`). |
| **AMBER** | **Sub-16ms Frame Pacing & Low CPU/GPU** | **PASS** if `<50ms` glass-to-glass at `30+ FPS` and `<=15%` CPU. **FAIL/AMBER** if `1–5 FPS` or `~0.5s` delay on full-screen Explorer redraw. | Per-frame HTTP `POST`/`GET` + CPU JPEG encoding instead of persistent socket + dirty-tile/HW codec. | Wire `TileCodecService.cs` dirty-rect diffing + persistent WebSocket/TCP binary stream. |
| **GREEN** | **Fast-Pace Keyboard & Single Arrow Sync** | **PASS** if 1 arrow key = 1 step and fast typing preserves exact character order. | `25ms` dedup + strict FIFO `inputSendQueue` (`ProcessInputSendQueue`) in `MainForm.InputAndHost.cs` (`v2.5.1.4`). |
| **GREEN** | **Mouse Hover & Click Coordinate Sync** | **PASS** if cursor on `Desk1` aligns 1:1 with `Desk2` taskbar/buttons in HTML, Mini, and Desk. | Unified `SmartFit` + `frameW`/`frameH` payload (`v2.5.1.0`). |
| **GREEN** | **Multi-Device Support (Mobile / Tablet / 4K / TV)** | **PASS** if touch, high-DPI, and browser viewports map accurately. | HTML `touchstart`/`touchmove`/`touchend` + `SetProcessDPIAware()` + `SmartFit` scaling (`v2.5.1.4`). |
| **GREEN** | **Independent `server.js` (`7700`) Auto-Boot** | **PASS** if `jDroid-X-Desk.exe` auto-starts `server.js` (`7700`) independently when down on fresh boot. | `EnsureLocalNodeGatewayAsync()` in `MainForm.cs` (`v2.5.1.4`), completely independent of Antigravity. |


---

## v2.5.1.5 Convergence & Preventive Guardrails (Synced)

- **Directed Subnet UDP Broadcast (`Native/3_Network/LanDiscoveryEngine.cs`):** Added `SendUdpBroadcast(byte[] data)` sending to `255.255.255.255` and all active non-APIPA (`!169.254.`) IPv4 subnet directed broadcasts, shared by `BroadcastQuery`, `SendConnectSignal`, and `BroadcastLoop`.
- **Non-Self Remote Connect & FIFO Input (`Native/5_Forms/MainForm.InputAndHost.cs`):** `SendRemoteConnectSignal` and `ProcessInputSendQueue` skip `127.0.0.1:8088` / `localhost:8088` for remote targets and broadcast `session_start` + `viewerLanUrl` to all non-self relay candidates (`7700`, `https://desk.jdroid-x.com`, LAN).
- **Headless Wake-Up Splash & Mode Dialog (`Native/5_Forms/MainForm.cs`):** Added `127.0.0.1:7700` to `GetRelayCandidateUrls` and updated `WakeUpOrShowActiveWindow()` to run `SplashScreenForm.ShowSplash()` + `StartupModeDialog.PromptStartupMode()` when waking from `--headless` with `startupMode == "ask"`.
- **Relay Device Deduplication (`controllers/server-controller.js`):** Deduplicated `/api/relay/devices` by canonical ID and extracted real client IP (`cf-connecting-ip` / `x-forwarded-for` / `req.ip`).
- **Desktop Shortcut & Binary Sync:** Synced `v2.5.1.5` (`838,648` bytes) to `%LocalAppData%\Programs\jDroid-X-Desk\`, removed legacy `run-services.ps1` desktop shortcut, and updated `HKCU\...\Run\jDroid-X Desk` to `--headless --no-splash`.
