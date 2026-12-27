# jDroid-X-Desk: Master Operational & RCA Issue Checklist

> **Version**: `v2.5.5.29` (Updated 2026-12-27 for `Dev / Prd / Desk / DeskBridge` segregation, single-service governance, and SHA-256 auto-updater).
> **Purpose**: A living, comprehensive Root Cause Analysis (RCA) checklist and diagnostic standard for resolving operational bugs, stream freezes, connection drops, and input failures across **jDroid-X-Desk** (Native C# WinForms Client, Node.js `DeskBridge` Gateway, and Web HTML5 Viewport).

---

## ⚡ 30-Second Quick-Triage Flowchart

When an active session fails or freezes, perform this quick triage first:

```
                      [Active Session Freezes / Fails]
                                     |
              +----------------------+----------------------+
              |                                             |
    [0. Dual-Desk Liveness Check]               [Check HUD / Frame Counter]
              |                                             |
      +-------+-------+                             +-------+-------+
      |               |                             |               |
[Both Desks Online] [One Desk Offline]         [FPS = 0]       [RTT = Timeout]
      |               |                             |               |
  (Test Remote Input) (Desk B Slept /           (Capture or      (Transport or
      |                App Exited)                Relay Stalled)  Tunnel Disconnected)
      |               |                             |               |
  Section 1       Section 0                     Section 2       Section 5
```

---

## 0. Dual-Desk Liveness & Presence Checklist (Are Both Desks Active?)

*MANDATORY STEP 0: Before analyzing stream pipelines, verify that both workstations are actively running the application and registered with the relay network.*

- [ ] **0.1 Desk A (Viewer / Controller) Liveness**:
  - [ ] Is the app open and visible on Desk A?
  - [ ] If Web Console: Is the browser tab active, or did Chrome/Edge suspend it due to tab discarding/battery saver?
  - [ ] If Native App: Is `jDroid-X-Desk.exe` running in Task Manager (`Get-Process -Name "jDroid-X-Desk"`)?
- [ ] **0.2 Desk B (Host / Remote Machine) Liveness**:
  - [ ] Is the app actually open and running on Desk B?
  - [ ] Check if the app crashed silently on Desk B or exited on unhandled exception.
  - [ ] Check if Desk B minimized to the **System Tray**:
    - When minimized, is the background Host Daemon (`StartHostDaemon()`) still active, or did the process suspend?
  - [ ] Check relay device registry: Has Desk B checked in within the last 15 seconds?
    ```powershell
    curl.exe -s http://127.0.0.1:12345/api/relay/devices
    # Or WAN:
    curl.exe -s https://desk.jdroid-x.com/api/relay/devices
    ```
    - Verify `data[]` contains Desk B's Desk ID and `lastSeen` timestamp is fresh (< 15000ms ago).
- [ ] **0.3 LAN Zero-Config Discovery Probe**:
  - [ ] If both machines are on the same Wi-Fi / LAN, probe LAN discovery table:
    ```powershell
    curl.exe -s http://127.0.0.1:12345/api/discovered-desks
    ```
    - Does Desk B appear in the discovered LAN desks list with its local IP (e.g. `192.168.1.X`)?
- [ ] **0.4 Power State, Sleep & Laptop Lid Check**:
  - [ ] Did Desk B go into **Sleep**, **Hibernate**, or **Modern Standby**?
  - [ ] If Desk B is a laptop: Did someone **close the laptop lid**?
    - On Windows, closing the lid disables display output and halts CPU threads unless set to *"When I close the lid: Do nothing"*.
- [ ] **0.5 Windows User Account & Session Lockout**:
  - [ ] Did Desk B lock Windows (`Win + L`) or switch user?
  - [ ] Did a screensaver activate on Desk B?
  - [ ] Did a remote RDP session disconnect on Desk B, leaving Windows in Session 0 / headless state?

---

## 1. Handshake, Consent & Security Authorization Checklist

*Use when Desk A attempts to connect to Desk B, but the session hangs indefinitely on "Connecting..." or stays frozen on the initial frame.*

- [ ] **1.1 Interactive Consent Prompt on Desk B**:
  - [ ] Does Desk B require user confirmation before allowing remote control?
  - [ ] Look at Desk B's physical screen: Is an **"Incoming Connection Request: Allow / Reject"** dialog waiting for someone to click **"Allow"**?
  - [ ] If unattended access is enabled, verify unattended password matches.
- [ ] **1.2 Passcode / Credential Expiration**:
  - [ ] Did the One-Time Passcode regenerate on Desk B?
  - [ ] Verify passcode entered in `#target-pass-input` matches Desk B's current active passcode.
- [ ] **1.3 Ghost / Zombie Session Disconnect**:
  - [ ] Did Desk B click "Disconnect" or close the session, while Desk A was not notified?
  - [ ] If the disconnect packet was dropped, Desk A will remain frozen on the last frame received.

---

## 2. Frozen Screen & Video Pipeline Checklist

*Use when the viewport stops updating, shows a black screen, or stays stuck on a static frame.*

- [ ] **2.1 Directionality Verification**:
  - [ ] Move mouse or hit `Win` key in the frozen viewer. Does the physical host respond?
    - If **YES**: Input loop is healthy; only the video capture/relay/render pipeline is broken.
    - If **NO**: Connection is completely dead or host process is frozen.
- [ ] **2.2 Host Screen Capture Daemon Liveness**:
  - [ ] Verify `isHostDaemonRunning` / `screenStreamerThread` is active on host:
    ```powershell
    Get-Process -Name "jDroid-X-Desk" -ErrorAction SilentlyContinue | Select-Object Id, CPU, Responding
    ```
  - [ ] Check if host GDI+ `CopyFromScreen` is failing due to a minimized or virtual desktop session.
  - [ ] Check if the host screen capture is sleeping on `Thread.Sleep(500)` due to `isServingViewer == false`.
- [ ] **2.3 Host Outbound Push Route**:
  - [ ] Check if host `PushLocalHostFrame()` is sending to the correct relay URL and port:
    - Does `GetRelayCandidateUrls()` include local port `12345` (Node.js Gateway)?
    - Is it attempting WAN URL `https://desk.jdroid-x.com` while offline?
  - [ ] Verify outbound push format: Is it utilizing `/api/relay/push_bin` (RAW binary) or hanging on `/api/relay/push_frame` (JSON Base64)?
  - [ ] Confirm request timeout on host is non-blocking (<= 1200ms).
- [ ] **2.4 Relay In-Memory Buffer & Cache Retention**:
  - [ ] Check relay buffer status:
    ```powershell
    curl.exe -s http://127.0.0.1:12345/api/relay/status
    ```
  - [ ] Verify frame age: Has the frame expired due to a premature eviction threshold (e.g. `timestamp < 30000ms`)?
  - [ ] **Key Normalization**: Does the target ID match between Host and Viewer?
    - Format mismatch check: `984-102-391` vs `984102391` vs `JDX-3C16-2B17`.
    - Both exact, normalized-alphanumeric, and hardware-ID keys must resolve to the active frame buffer.
- [ ] **2.5 Viewer Frame Pull Loop (DevTools Network Tab)**:
  - [ ] Are GET requests for `/api/relay/frame_bin` actively firing?
    - **HTTP 200**: Frame received. If canvas is still frozen, inspect decode step.
    - **HTTP 204**: Relay has no frame stored for target ID (Host is not pushing).
    - **ERR_CONNECTION_REFUSED / TIMED_OUT**: Gateway is unreachable.
- [ ] **2.6 Viewer Canvas Render & Decode**:
  - [ ] Check browser console for `ImageDecodeError` or `createImageBitmap` rejection.
  - [ ] Ensure canvas dimensions (`canvas.width`, `canvas.height`) match incoming stream bitmap dimensions.
  - [ ] Check for background tab throttling: Did the viewer minimize or blur the browser tab? (`visibilitychange` handling).

---

## 3. Infinite Mirror Loop (Hall of Mirrors) Checklist

*Use when the screen recursively captures itself in an infinite visual tunnel.*

- [ ] **3.1 Self-Connection Prevention**:
  - [ ] Check if user entered their own local Host Desk ID as the target.
  - [ ] Verify self-connection blocker fires in both Native C# (`InitiateConnectToTargetId`) and Web JS (`connectBtn.click`).
  - [ ] Verify alert toast: *"Cannot connect to your own Desk ID. Connect from another workstation to avoid infinite screen recursion."*
- [ ] **3.2 Dedicated Loopback Shield HUD**:
  - [ ] Ensure local preview/mirror mode calls `RenderLoopbackShieldScreen` instead of GDI `CopyFromScreen`.
  - [ ] On web canvas, verify `renderAntiRecursionShield()` displays real telemetry without recursive pixel sampling.
- [ ] **3.3 Window Exclusion from Capture**:
  - [ ] If local screen capture is active on the same desktop, ensure viewport canvas does not capture its own display bounds.

---

## 4. Input Relay & Remote Control Checklist

*Use when screen is visible, but mouse clicks, cursor moves, or keystrokes do not affect the host.*

- [ ] **4.1 Viewer Input Event Dispatch**:
  - [ ] In browser DevTools Network, verify POST `/api/relay/push_input` or `/api/relay/input` on mouse click/keyboard press.
  - [ ] Check payload structure: Contains `{ targetId, type: "mouse"|"key", x, y, btn }`.
- [ ] **4.2 Server Queue Contract**:
  - [ ] Ensure server stores inputs in `relayInputs` map keyed by both raw ID and clean alphanumeric ID.
  - [ ] Verify GET `/api/relay/input` returns both `events: [...]` AND `inputs: [...]` for legacy/native compatibility.
- [ ] **4.3 Host Input Pull Daemon**:
  - [ ] Is host actively polling `/api/relay/pull_input/<hostId>` every 30-50ms?
  - [ ] Check native C# deserialization: Does it inspect `dict["inputs"]` OR `dict["events"]`?
- [ ] **4.4 Win32 Native Input Injection (`user32.dll`)**:
  - [ ] Are permissions enabled: `hostPermissionAllowInput == true`?
  - [ ] Is input blocked: Did remote trigger `block_input` or is `isLocalInputBlockedByRemote == true`?
  - [ ] Coordinate scaling check: Are viewer canvas coordinates properly mapped to host primary monitor resolution (`SetCursorPos(realX, realY)`)?
  - [ ] Check mouse button flags: `MOUSEEVENTF_LEFTDOWN`, `MOUSEEVENTF_LEFTUP`, `MOUSEEVENTF_RIGHTDOWN`.

---

## 5. Network, Relay & Active Engine Checklist

*Use when machines cannot discover each other, connection times out, or RTT is excessive.*

- [ ] **5.1 Listening Port Verification**:
  - [ ] Verify active listeners on the host/relay:
    ```powershell
    netstat -ano | findstr "LISTENING" | findstr "7700 8088 8089 8090 12345"
    ```
    - Port `7700`: Primary Node.js Express Gateway (`DeskBridge/server.js`) & Cloudflare Tunnel Ingress.
    - Port `12345`: Secondary Fallback Express Port.
    - Port `8088`: Native WinForms Embedded Relay / Colab Relay Hub.
    - Port `8089`: LAN Discovery UDP Broadcast.
    - Port `8090`: P2P UDP Hole-Punching Socket.
- [ ] **5.2 Active Streaming Engine Mode**:
  - [ ] Check configured engine in `database.json`:
    ```powershell
    curl.exe -s http://127.0.0.1:12345/api/admin/config
    ```
    - If `activeEngine` is set to `guacd`, `moonlight`, or `colab`, verify that the external engine daemon is actually running on its assigned port.
    - If the external engine is down, switch active engine back to `NodeRelayHub` (in-memory zero-dependency engine).
- [ ] **5.3 Cloudflare Tunnel / Public Relay Liveness**:
  - [ ] Check `colab_tunnel.txt` (at `Desk` root) and `DeskBridge/windows_rdp.yaml` for active tunnel config.
  - [ ] Verify **exactly 1** `cloudflared.exe` process is running from `DeskBridge\cloudflared.exe`:
    ```powershell
    Get-CimInstance Win32_Process -Filter "Name='cloudflared.exe'" | Select-Object ProcessId, ExecutablePath, CommandLine
    ```
  - [ ] Probe public domain: `curl.exe -s --max-time 4 https://desk.jdroid-x.com/api/version` (Must return HTTP 200).
- [ ] **5.4 Firewall & Windows Defender Block**:
  - [ ] Ensure Windows Firewall rule exists for inbound connections on the assigned ports:
    ```powershell
    netsh advfirewall firewall show rule name="jDroid-X-Desk"
    ```

---

## 6. OS, Display & Headless Hardware Quirks Checklist

*Use when capture freezes without software error messages.*

- [ ] **6.1 Windows UAC / Secure Desktop Lockout**:
  - [ ] Did an Administrator prompt or Windows Credential dialog appear on host?
  - [ ] Standard user-mode GDI capture cannot read the Winlogon/Secure Desktop. The screen will pause until UAC is dismissed.
- [ ] **6.2 Multi-Monitor & Wrong Screen Capture**:
  - [ ] Does Desk B have multiple monitors attached?
  - [ ] Did the capture engine select `Screen.AllScreens[1]` (Monitor 2) which is empty or powered off?
  - [ ] Verify capture targets `Screen.PrimaryScreen` or the active focused monitor.
- [ ] **6.3 Headless Machine (No Physical Monitor Attached)**:
  - [ ] Is Desk B a headless server / minipc with no monitor plugged into the HDMI/DP port?
  - [ ] Windows disables display rendering on headless GPUs (0x0 desktop bounds).
  - [ ] Solution: Use an HDMI Dummy Plug / Virtual Display Driver.
- [ ] **6.4 Display Resolution & DPI Scale Change**:
  - [ ] Did the host change resolution, attach an external monitor, or dock/undock?
  - [ ] Verify capture thread detects `SystemEvents.DisplaySettingsChanged` and reallocates bitmap buffers.
- [ ] **6.5 GPU Driver Timeout (TDR)**:
  - [ ] Check Windows Event Viewer for Event ID 4101 (GPU driver crash and recovery).
  - [ ] Restart application if DirectX/GDI surfaces lost hardware acceleration.

---

## 7. UI/UX & State Synchronization Checklist

*Use when visual controls desynchronize between Native app and Web console.*

- [ ] **7.1 Re-entrancy & Toast Spam**:
  - [ ] Are notification toasts firing multiple times (e.g. repeated "Theme applied" alerts)?
  - [ ] Verify `isUpdatingThemeProgrammatically` re-entrancy flags and debounce locks are active.
- [ ] **7.2 Connection Button State Sync**:
  - [ ] When connected, do both Header action bar and Card buttons show `✕ Disconnect` in red?
  - [ ] When disconnected, do buttons revert to `⚡ Connect` without requiring a page refresh?
- [ ] **7.3 Canonical Controller Entrypoint Check**:
  - [ ] Confirm `app.js` is the canonical web console script and `controllers/app-controller.js` is its thin MVC shim (do **not** expect byte-equality):
    ```powershell
    Get-Item "jDroid-X-Desk-Dev\app.js","jDroid-X-Desk-Dev\controllers\app-controller.js" | Select-Object Name, Length
    ```

---

## 9. Tethering, Multi-Desk Synchronization & Auto-Updater Checklist

*Use when multiple Desks connect, disconnect, or exhibit feature/version divergence.*

- [ ] **9.1 Graceful Disconnect & Anti-Frozen Screen Notification**:
  - [ ] When Desk 1 closes the app (Window `X`, Tray Exit, or Taskkill), does Desk 2 immediately receive a toast notification: *"Connection Closed: Remote Desk has ended the session or closed the application."*?
  - [ ] Verify `SendRemoteDisconnectSignal` sends a high-priority `session_close` event to candidate relay URLs (`/api/relay/push_input` and `/api/relay/disconnect`).
  - [ ] Does Desk 2's viewport canvas instantly reset from the frozen last frame back to the Welcome/Dashboard Cards?
  - [ ] Do symmetric connection ribbon buttons revert from `✕ Disconnect` back to `⚡ Connect` (green) automatically?
  - [ ] Does the binary stream reader in `FrameReceiverWorker` detect socket EOF (`hRead < 8`) and tear down the session in <50ms without waiting for a timeout?
  - [ ] If network is abruptly severed or host power is cut, does the 5-second failsafe radar (`DateTime.UtcNow - lastFrameReceivedUtc > 5.0`) cleanly abort the session and prevent indefinite freeze?

- [ ] **9.2 Version, Size & SHA-256 Check (Zero-Cache Auto-Updater)**:
  - [ ] When Desk 2 checks for updates, does it query GitHub Contents API (`Accept: application/vnd.github.v3.raw`) before `raw.githubusercontent.com` and validate `/api/version`?
  - [ ] Does `version.json` contain matching `version`, `exeSize`, and `sha256` against `AssemblyInfo.cs` and `jDroid-X-Desk.exe`?
  - [ ] Does the background updater verify PE header validity (`MZ`), exact `exeSize`, and `sha256` before prompting the user?
  - [ ] Upon selecting *"⚡ Restart & Sync Now"*, does the updater safely swap `jDroid-X-Desk.exe` and relaunch cleanly?

- [ ] **9.3 Stale Relay Buffer Flushed on Session Teardown**:
  - [ ] When a session is closed or aborted, does the relay delete stale frame buffers (`_binaryFrames.Remove(targetId)` and `relayFrames.delete(targetId)`)?
  - [ ] Does this prevent subsequent viewers from seeing stale frozen frames from hours ago?

- [x] **9.4 Connection Acceptance Handshake & Access Control Gate**:
  - [x] When Desk 1 enters Desk 2's code and clicks `Connect`, does Desk 1 dispatch an invite (`POST /api/invites`) and hold in Amber status (`AWAITING REMOTE ACCEPTANCE...`) without streaming or sending inputs?
  - [x] Does Desk 2 receive incoming session notification modal with `Accept` and `Reject` options?
  - [x] While unapproved, do Desk 2's relay endpoints (`/api/relay/pull_bin`, `/api/relay/pull_frame`, `/api/relay/push_input`) reject unauthorized requests with HTTP 403 Forbidden?
  - [x] Does `ExecuteRemoteInputEvent` drop all incoming mouse/keyboard actions until Desk 2 explicitly authorizes the viewer?
  - [x] Upon Desk 2 clicking `[Accept]`, does Desk 2 authorize Desk 1 (`AuthorizeViewer`), triggering Desk 1 to transition to `CONNECTED & ACTIVE` and begin remote display and control?
  - [x] Upon Desk 2 clicking `[Reject]`, does Desk 1 transition to `CONNECTION DECLINED` and reset cleanly?

- [x] **9.5 Native C# OOPS MVC Modularization & Build Verification**:
  - [x] Is the native C# codebase decomposed into **32 `.cs` modules** across 5 architectural layers in `Native/` (`1_Models/`, `2_Services/`, `3_Network/`, `4_UI_Controls/`, `5_Forms/`)?
  - [x] Does `compile_native.bat` successfully compile all `Native\**\*.cs` files using .NET Framework 4.8 `csc.exe` into `jDroid-X-Desk.exe` (`v2.5.5.29`, Authenticode `Valid`, embedding the real 678-line `DeskBridge\services\colab-relay-service.py`)?
  - [x] Does `DeskBridge/server.js` enforce Single Source of Truth (SSOT) canonical route mapping from parent `Desk` root and block `/DeskBridge/*` with `HTTP 403`?
  - [x] Does `test.js` resolve dual-path `DeskBridge/` files and snapshot/restore database state?

---

## 10. Segregated `Dev / Prd / Desk / DeskBridge`, Security & Single-Service Checklist (`v2.5.5.29+`)

- [x] **10.1 Workspace Segregation**:
  - [x] `jDroid-X-Desk-Dev/` holds development source, tests, docs, `Native/`, and `DeskBridge/` (tracked in git).
  - [x] `jDroid-X-Desk-Prd/` mirrors the `Desk + DeskBridge/` topology with zero dev leaks (`.gitignore`d).
- [x] **10.2 Single-Service Governance**:
  - [x] `DeskBridge/scripts/run-services.ps1` (OS mutex) is the **sole** service owner for `DeskBridge/server.js` and `cloudflared.exe`.
  - [x] `DeskBridge/services/process-supervisor.js` does not spawn duplicate `cloudflared.exe` processes automatically (requires `BRIDGE_SUPERVISE_TUNNEL=1` or explicit `{ force: true }` API call).
  - [x] Empty `tunnelId` is safely ignored (no blank `cloudflared tunnel run ""` or wildcard `taskkill`).
- [x] **10.3 HTTP Security Boundary (`STATIC_DENY_REGEX`)**:
  - [x] All `/DeskBridge/*` backend files and `/database.json` return **`HTTP 403`**.
  - [x] App/API routes (`/api/version`, `/api/health`, `/api/health/summary`, `/api/system/tier-features`, `/api/gateway/routes`, `/index.html`) return **`HTTP 200`**.
- [x] **10.4 PRD Zero-Leak Parity**:
  - [x] `jDroid-X-Desk-Prd/database.json` and embedded EXE `database.json` have `sessions=0`, `tunnelId=""`, `leak=False`.
  - [x] `jDroid-X-Desk-Prd/jDroid-X-Desk.exe` passes `--test` self-verification (`dxgiSupported`, `tileCodecReady`, `p2pUdpReady` all `true`).
- [x] **10.5 Runtime Streaming & Input Invariants**:
  - [x] `X-Session-Token` parity enforced on `pull_bin`/`pull_frame`.
  - [x] 1-in-flight cloud frame backpressure (`isCloudFramePushing`, `<= 1280px`, `Quality 45L`).
  - [x] FIFO sequential input dispatch with `25ms` same-key dedup.
  - [x] 3-tier Feature Matrix (`Web ⊂ Mini ⊂ Desk`) SSOT at `config/tier-features-registry.json`.

---

## 8. Diagnostic CLI Toolkit (Rapid Execution)

Run these diagnostic commands to gather immediate state across all subsystems:

| Target Domain | Diagnostic One-Liner Command |
| :--- | :--- |
| **Both Desks Online?** | `curl.exe -s --max-time 3 http://127.0.0.1:7700/api/relay/devices` |
| **Check App Version & Size** | `curl.exe -s --max-time 3 http://127.0.0.1:7700/api/version` |
| **Probe Embedded Relay (8088)** | `curl.exe -s --max-time 3 http://127.0.0.1:8088/api/version` |
| **LAN Desks Discovered?** | `curl.exe -s --max-time 3 http://127.0.0.1:7700/api/discovered-desks` |
| **Verify `/DeskBridge/*` Blocked** | `curl.exe -s -o NUL -w "%{http_code}" --max-time 3 http://127.0.0.1:7700/DeskBridge/services/process-supervisor.js` *(expect `403`)* |
| **Process Status** | `Get-CimInstance Win32_Process \| Where-Object { $_.Name -in @('jDroid-X-Desk.exe','node.exe','cloudflared.exe') } \| Select-Object ProcessId, Name, CommandLine` |
| **Port Listeners** | `netstat -ano \| findstr "LISTENING" \| findstr "7700 8088 8089 8090 12345"` |
| **Relay Health** | `curl.exe -s --max-time 3 http://127.0.0.1:7700/api/relay/status` |
| **Active Engine Probe** | `curl.exe -s --max-time 3 http://127.0.0.1:7700/api/admin/config` |
| **Start Single Bridge Service** | `powershell -NoProfile -ExecutionPolicy Bypass -File "jDroid-X-Desk-Dev\DeskBridge\scripts\run-services.ps1"` |
| **Test Suite Run (from Dev)** | `cd jDroid-X-Desk-Dev; npm test` |
| **Compile Modular Native C#** | `cd jDroid-X-Desk-Dev; cmd.exe /c compile_native.bat` |

---

## 📝 Continuous Improvement & Gap Register

*Log newly discovered failure modes, edge cases, or platform quirks here:*

| Date | Defect Description | Root Cause | Preventive Check Added |
| :--- | :--- | :--- | :--- |
| 2026-12-27 | Segregation into `Dev / Prd / Desk / DeskBridge` exposed `/DeskBridge/*` over Express static mount, created `:12345` `EmbeddedRelayServer` conflict, duplicate `cloudflared.exe` race, and 19-line stub embed bug | Missing `deskbridge\/` in `STATIC_DENY_REGEX`, single-root path checks, unguarded `process-supervisor.js` spawn, and `compile_native.bat` embedding strangler stub | Section 10.1–10.5 (`STATIC_DENY_REGEX`, single-service `run-services.ps1` owner, dual-path C#/JS/Python, real 678-line relay embed, PRD leak scan) |
| 2026-10-23 | Monolithic native codebase exceeds maintenance bounds | 12k lines in single C# file; duplicate 246KB web controllers and views violating Ponytail rules | Section 9.5 (32 modules in `Native/`, `compile_native.bat`, canonical route mapping in `DeskBridge/server.js`, auto-restoring test DB) |
| 2026-10-23 | Desk 1 gets remote control & screen before Desk 2 accepts | Desk 1 immediately connected without waiting for invite acceptance; relays and input executor had no approval gate | Section 9.4 (Invite state polling, 403 Forbidden relay gate, viewer authorization before frame pull/input push) |
| 2026-10-23 | Screen frozen when one app closes / disconnects | No `session_close` signal was sent on close; `FrameReceiverWorker` looped indefinitely rendering stale bitmap without timeout | Section 9.1 (`SendRemoteDisconnectSignal`, `session_close` event, 5s radar timeout) |
| 2026-10-23 | Desks out of sync / feature divergence across systems | Endpoints running differing executable versions/sizes without automatic background synchronization | Section 9.2 (Automatic `/api/version` size check, background staged download, `apply_update.bat` restart) |
| 2026-10-23 | Screen frozen on remote side mid-session | Desk B was not confirmed active / Relay frame eviction (<30s) / Target ID format mismatch / Native input key contract (`inputs` vs `events`) | Section 0.1, 0.2, 2.4, 4.2 |
| 2026-10-23 | Repeated incoming session dialogs (never dismisses) | Ephemeral TCP client port in `ep` changed on every HTTP request, failing `ep == lastApprovedViewerEndpoint` | Section 1.1, 1.2 |
| 2026-10-23 | Input works but screen is frozen | Synchronous HTTP POST to external relays (`timeout=3500ms`) blocked host GDI capture thread to 0.2 FPS | Section 2.3 |
| 2026-10-23 | Stuck in infinite mirror loop | User connected to own Desk ID; raw `CopyFromScreen` in preview | Section 3.1, 3.2 |
| 2026-10-22 | Repeated theme applied notification toasts | Programmatic theme update triggered event handler recursively | Section 7.1 |
| *Open* | Windows UAC prompt causes black frame | Winlogon Secure Desktop boundary | Section 6.1 |
| *Open* | Laptop lid closed stops capture | Windows OS display power management | Section 0.4 |
| *Open* | Headless PC has 0x0 resolution | GPU disables display pipe without HDMI load | Section 6.3 |

