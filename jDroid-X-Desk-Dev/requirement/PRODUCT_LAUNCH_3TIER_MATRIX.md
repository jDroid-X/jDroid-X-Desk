# jDroid-X-Desk — Product Launch Requirement Document
## 3-Tier Product Architecture, Feature & Icon Matrix (`Web ⊂ Mini ⊂ Desk`)

- **Product:** jDroid-X-Desk
- **Document ID:** `REQ-LAUNCH-3TIER-001`
- **Date:** 2026-12-20
- **Architecture Standard:** Dynamic OOPS-based MVC (Single Source of Truth, Call-by-Reference, Zero Duplication)
- **Tier Hierarchy:** **Tier 1: Web (Lite)** ⊂ **Tier 2: Mini Desk (Standard)** ⊂ **Tier 3: Full Desk (Full + Admin)**
- **Presentation Standard:** 3-Column Tier Comparison Matrix (Lite → Standard → Full & Admin)

---

## 1. Core Architectural Mandate

Every feature, icon, tooltip, event handler, validation rule, and theme token **MUST be defined once** in the shared **Model + Controller** layer. Each product tier exposes only its authorized subset via a single capability filter (`TierCapability`: `Web`, `Mini`, `Desk`):

- **Model (SSOT):** `Native/1_Models/NativeDataModels.cs`, `Native/1_Models/DatabaseContext.cs`, `models/db-context.js`
- **Controller (Shared Engine & Logic):** `Native/3_Network/RelaySessionController.cs`, `MainForm` (parent controller for native actions, validation, incoming-session consent, and telemetry), and the planned `Native/4_UI_Controls/DeskSessionToolbarBuilder.cs`
- **Views (Tier Projections — Zero Duplicated Logic):**
  - **Tier 1 (`Web`):** `index.html` / `app.js` (via `server.js` on port `7700` / `https://desk.jdroid-x.com`)
  - **Tier 2 (`Mini`):** `Native/5_Forms/MiniDeskForm.cs` (default compact native widget inside `jDroid-X-Desk.exe`)
  - **Tier 3 (`Desk`):** `Native/5_Forms/MainForm.cs` + `MainForm.Layout.cs` / `MainForm.ConsoleView.cs` / `MainForm.Subviews.cs` (full studio & admin control inside `jDroid-X-Desk.exe`)

---

## 2. 3-Tier Feature & Icon Matrix

| **FEATURES / EDITION** | **jDroid-X Web (Lite)**<br>*Browser • Zero Install* | **jDroid-X Mini (Standard)**<br>*Compact Native Widget* | **jDroid-X Desk (Full & Admin)**<br>*Full Studio & Control* |
|---|:---:|:---:|:---:|
| **Target Footprint** | Minimum icons (Browser) | Medium icons (Quick-Connect) | Full icons (Studio + Admin) |
| **Access / Entry** | `desk.jdroid-x.com` / `:7700` | `jDroid-X-Desk.exe` (Default) | `jDroid-X-Desk.exe` (Full) |
| **9-Digit Desk ID (`XXX-XXX-XXX`) & Copy** | ✔ | ✔ | ✔ |
| **9-Digit Desk ID Memory (Recent History)** | ✔ *(Implemented — `localStorage` + `/api/settings`)* | ✔ | ✔ |
| **Self-Connection Anti-Mirror Guard** | ✔ | ✔ | ✔ |
| **Light / Dark & Accent Theme Switch** | ✔ | ✔ | ✔ |
| **Live Viewport & Scaling (`SmartFit` / `1:1` / `Stretch`)** | ✔ | ✔ | ✔ |
| **Fullscreen / Immersive (`F11`)** `⛶` | ✔ | ✔ | ✔ |
| **Latency / Telemetry HUD** `⌛` | ✔ | ✔ | ✔ |
| **Refresh Stream / Keyframe** `🔄` | ✔ | ✔ | ✔ |
| **Monitor Switch (`1` / `All`)** `🖵 1` | ✔ | ✔ | ✔ |
| **Bi-Directional Clipboard Sync** `📋` | ✔ | ✔ | ✔ |
| **In-Session Chat** `💬` | ✔ | ✔ | ✔ |
| **Whiteboard Annotation Pen** `✏️` | ✔ | ✔ | ✔ |
| **Add to Favorites** `★` | ✔ | ✔ | ✔ |
| **Session Options & Disconnect** `☰` | ✔ | ✔ | ✔ |
| **Try Different Connection Routes (Direct IP / LAN / P2P / Tunnel / Relay)** | Cloud / WebRTC | ✔ (All 6 routes) | ✔ (All 6 routes) |
| **Privacy Mode (Blank Host Screen)** `⦸` | | ✔ | ✔ |
| **Swap Sides (`Desk1 ⇄ Desk2`)** `⇔` | | ✔ | ✔ |
| **Screenshot to Disk & Clipboard** `📸` | | ✔ | ✔ |
| **Block Remote Physical Input** `🚫` | | ✔ | ✔ |
| **Loopback / Anti-Recursion Shield** `🛡️` | | ✔ | ✔ |
| **Actions Menu (`Ctrl+Alt+Del`, `Lock`, `TaskMgr`, `Cmd`, `Restart`)** `⚡` | `SAS` only | ✔ | ✔ |
| **Keyboard Menu (`Win`, `Alt+Tab`, `Alt+F4`, Paste Keys, Scancodes)** `⌨️` | Basic virtual keys | ✔ | ✔ |
| **File Transfer** `🗄️` | | Quick Trigger | **Dual-Pane Explorer** |
| **Record Session Video** `📹 PRO` | | ✔ | ✔ |
| **Remote UAC / Admin Elevation** `🛡️` | | | ✔ |
| **Fleet / Address Book Manager** | | | ✔ |
| **Connection History & Audit Logs** | | | ✔ |
| **Settings & Relay Studio (Ports, Tokens, Cooldowns, Heartbeat)** | | | ✔ |
| **Server Admin & Engines (`RustDesk`, `Sunshine`, `Guacamole`, `Colab`)** | | | ✔ |
| **Bottom Dock (`PowerShell`, `Relay Traffic Logs`, `System Diagnostics`)** | | | ✔ |
| **Launch Action** | **Open Web** | **Launch Mini** *(Default)* | **Open Full Desk** |

---

## 3. Connection & Transport Architecture (6 Active Routes)

All native routes are resolved in priority order by `Native/3_Network/RelaySessionController.cs` and configured in `ConnectionSettings` (`Native/1_Models/NativeDataModels.cs`):

1. **Direct IP / Endpoint** — `http://<IP>:8088`
2. **Zero-Config LAN P2P (UDP Auto-Discovery)** — UDP `8089` discovery + HTTP `8088` (`LanDiscoveryEngine.cs`)
3. **Direct P2P UDP Hole-Punch** — UDP `8090` + ID Server `relay.jdroid-x.net:21116` (`P2PUdpEngine.cs`)
4. **Cloudflare Tunnel (Named & Quick Tunnel)** — `https://desk.jdroid-x.com` / `*.trycloudflare.com`, tunnel port `7700` (`CloudflareTunnelEngine.cs`)
5. **Cloud / Google Colab Relay Bridge** — `https://desk.jdroid-x.com` / `colab_tunnel.txt` (`colab_relay_server.py`)
6. **Local Embedded Relay & Node.js Web Gateway** — `127.0.0.1:8088` (`EmbeddedRelayServer.cs`) & `127.0.0.1:7700` (`server.js`)

*(Auxiliary support: `proxyServer` field in `ConnectionSettings`, plus relay-assisted LAN lookup via `/api/relay/devices` and `/api/signaling/directory`.)*

### Optional Pluggable Remote Engines (`database.json` & `scripts/`)
- `jdroidRelay` — jDroid-X Async Binary Relay (Colab / Cloud Bridge)
- `rustdesk` — RustDesk Direct Match P2P (`scripts/start-rustdesk.bat`)
- `sunshine` — Sunshine & Moonlight Ultra-Low-Latency (`scripts/start-sunshine.bat`)
- `guacamole` — Apache Guacamole + FreeRDP HTML5 Gateway (`scripts/start-guacamole.bat`)

---

## 4. Pre-Launch REA / RCA Findings & Required Engineering Fixes

### 4.1 Missing 9-Digit Desk ID Memory (P1)
- **Root Cause:**
  1. `GeneralSettings` (`Native/1_Models/NativeDataModels.cs`) lacks `lastConnectedDeskId` and `recentDeskIds`.
  2. `DatabaseContext.Sessions.Add(...)` (`MainForm.ConsoleView.cs`) only fires on **disconnect** (not on connect) and hardcodes `type = "Direct P2P"`.
  3. Neither `MiniDeskForm.txtRemoteDeskCode` nor `MainForm.txtTargetId` hydrates the last connected ID or shows a recent-ID autocomplete/dropdown list.
- **Requirement:**
  - Add `string lastConnectedDeskId` and `List<string> recentDeskIds` (capped LRU, max 15) to `GeneralSettings`.
  - Add `DatabaseContext.RecordRecentDeskId(string deskId)` (dedupe, move to index `0`, persist to `database.json`).
  - Bind both Mini Desk and Full Desk target inputs via one shared helper to display the last ID and offer selectable history.
  - Persist equivalent recent Desk IDs in `Web` mode (`localStorage` / backend `/api/settings`).

### 4.2 OOPS/MVC Deduplication & Shared Toolbar Registry (P1)
- **Root Cause:**
  1. `MiniDeskForm.cs` (1,993 lines) inherits directly from `Form` and duplicates `OnViewerActivity` authorization logic, theme hydration, Desk ID formatting/anti-mirror checks, and toolbar button creation.
  2. `MainForm.BuildFloatingSessionToolbar()` (`MainForm.ConsoleView.cs`) builds a separate toolbar that omits 8 existing `MainForm` public handlers (`TogglePrivacyMode`, `GetSessionDiagnostics`, `AddCurrentTargetToFavorites`, `ShowKeyboardMenu`, `ShowElevationMenu`, `ToggleSessionRecording`, `ToggleWhiteboard`, `ShowSessionOptionsMenu`).
  3. `MiniDeskForm` hides `btnElevation` and lacks direct toolbar buttons for Loopback Shield, Sync Clipboard, Screenshot, Block Remote Input, and Explorer.
- **Requirement:**
  - Create `Native/4_UI_Controls/DeskSessionToolbarBuilder.cs` holding the single canonical catalog of `DeskActionDescriptor` items tagged with minimum `TierCapability` (`Web`, `Mini`, `Desk`).
  - Centralize `ValidateAndNormalizeTargetDeskId(...)` and `HandleIncomingViewerActivity(Form owner)` on `MainForm` so `MiniDeskForm` calls them by reference with zero duplicated logic.
  - Preserve legacy entry points via call-by-reference adapters (do not delete earlier working code).

---

## 5. Product Launch Acceptance Criteria

- [ ] **Single Source of Truth:** All shared toolbar icons, tooltips, and handlers live in one canonical catalog (`DeskSessionToolbarBuilder.cs`).
- [ ] **Strict Tier Ladder:** `Web` shows minimum browser-safe controls; `Mini` adds native session/P2P controls; `Desk` enables full studio, UAC elevation, engines, and admin controls.
- [ ] **Desk ID Memory Working Across Restarts:** Last connected 9-digit Desk ID displays automatically and recent IDs are selectable in **Web**, **Mini Desk**, and **Full Desk**.
- [ ] **Zero Duplicate Authorization / Validation Code:** Incoming session consent, theme sync, 9-digit formatting, and anti-mirror guard execute through shared controller methods.
- [ ] **Build Verification:** `Get-Process jDroid-X-Desk` confirmed empty before running `compile_native.bat`; clean compilation produces updated `jDroid-X-Desk.exe`.
- [ ] **Documentation Parity:** `README.md` / launch portal (`index.html`) updated to reflect the approved 3-tier matrix.

---

## 6. Web (Lite) Core Features Deep-Dive REA/RCA, Coordinate Tree & HITL SOP (2026-12-20)

> **Scope:** Strictly Tier 1 **jDroid-X Web (Lite) — Browser • Zero Install** (`index.html`, `app.js`, `views/*.js`, `models/*.js`, `controllers/*.js`, `routes/*.js`, `config/tier-features-registry.json`).
> **Cross-Reference Drift Flagged:** `config/tier-features-registry.json` currently marks all Web (Lite) features `"status": "verified"` with C# native mitigations (`DeskSessionToolbarBuilder`, `MainForm.GetSessionDiagnostics()`, `STA thread`), contradicting real Web code status (`8 RED / 3 AMBER / 2 GREEN`). Must split `webStatus` from native `mini`/`desk` status.
> **Note on Closed-Loop Parity:** `Start → Connect → Active → Collaborate/Display → Disconnect → Clean State → Start` must remain 100% synchronized with zero leaked listeners, stale overlays, stuck modifiers, or unpurged pollers.

### 6.1 Coordinate Tree (`ROOT ⊃ BR ⊃ EL ⊃ FE ⊃ BE ⊃ DB`) — Web (Lite) Master Plan

```text
ROOT: jDroid-X Web (Lite) CORE FEATURES MASTER PLAN (Zero Install • Browser)
│
├── 💼 [BR]₁: Identity, Anti-Mirror & Recent Desk Memory (Start State)
│    ├── 🖱️ [EL]₁․₁: 9-Digit Desk ID (`XXX-XXX-XXX`) & Clipboard Copy
│    │    ├── 🖥️ [FE]₁․₁․₁: `#portal-local-device-id`, `#ribbon-local-desk-id`, `#btn-ribbon-copy-local-id`, `#copy-id-btn`
│    │    │    ├── Validation & Conditions:
│    │    │    │    - FR1: Always read via `getLocalDeviceId()` SSOT (reject placeholder `JDX-INIT-0000` with retry/warning)
│    │    │    │    - FR2: Copy uses `navigator.clipboard.writeText` on HTTPS; fallback hidden `textarea` + `execCommand('copy')` on HTTP LAN
│    │    │    │    - Pass: Valid 9-digit / `JDX-` ID copied & confirmed toast | Fail: Empty/placeholder ID blocks copy & shows warning toast
│    │    │    └── ⚙️ [BE]₁․₁․₁․₁: `services/desk-identity-service.js` + `GET /api/system/info`
│    │    │         ├── Validation & Conditions: BFR1: Bind `local_desk_identity.json` to `os.hostname()` | Pass: Deterministic ID returned | Fail: Regenerate from hardware fingerprint, never hardcode fallback ID
│    │    │         └── 🗄️ [Master DB [Online/Offline]]₁․₁․₁․₁․₁: `local_desk_identity.json` + `database.json` (`settings.general`)
│    │    │              └── 🗄️ [Sub Master/Fact DB]₁․₁․₁․₁․₁․₂: `database.json` (`clients[]` identity registry)
│    │    │                   └── 🗄️ [Transaction DB]₁․₁․₁․₁․₁․₁․₂: `database.json` (`logs[]` capped 500 / 7-day purge)
│    ├── 🖱️ [EL]₁․₂: Self-Connection Anti-Mirror Guard
│    │    ├── 🖥️ [FE]₁․₂․₁: Shared `validateTargetNotSelf(targetId)` called by Connect (`app.js:2994`) & Stream Start (`app.js:4067`)
│    │    │    ├── Validation & Conditions:
│    │    │    │    - FR1: Normalize digits (`replace(/\D/g,'')`), uppercase `JDX-XXXX-XXXX`, AND block `localhost` / `127.0.0.1` self-origin loops
│    │    │    │    - FR2: Compare against `getLocalDeviceId()` (includes `portal-local-device-id`, `local-device-id`, `ribbon-local-desk-id`)
│    │    │    │    - Pass: Self-target blocked BEFORE network call & shows Anti-Recursion Shield | Fail: Never initiates relay/invite loop
│    │    │    └── ⚙️ [BE]₁․₂․₁․₁: `POST /api/signaling/propose` + `POST /api/invites`
│    │    │         ├── Validation & Conditions: BFR1: Reject `sourceId === targetId` (normalized) with HTTP 400 | Pass: Clean rejection | Fail: Never create self-proposal in `activeProposals`
│    │    │         └── 🗄️ [Master DB [Online/Offline]]₁․₂․₁․₁․₁: `database.json` (`invites[]`)
│    │    │              └── 🗄️ [Sub Master/Fact DB]₁․₂․₁․₁․₁․₂: `database.json` (`sessions_active[]`)
│    │    │                   └── 🗄️ [Transaction DB]₁․₂․₁․₁․₁․₁․₂: `database.json` (`logs[]` `SECURITY_AUDIT`)
│    └── 🖱️ [EL]₁․₃: 9-Digit Desk ID Memory (Recent History — Gap Reconciliation)
│         └── 🖥️ [FE]₁․₃․₁: `#target-id-input` LRU Recent Dropdown (max 15) + Last ID hydration
│              ├── Validation & Conditions:
│              │    - FR1: Deduplicate, move latest connected ID to index `0`, cap length at `15`
│              │    - FR2: Persist in `localStorage` (`jdx_recent_desk_ids`) AND sync to `/api/settings` when online
│              │    - Pass: Survives browser reload | Fail: Corrupted JSON falls back cleanly to `[]`
│              └── ⚙️ [BE]₁․₃․₁․₁: `GET/PUT /api/settings` (`general.lastConnectedDeskId`, `general.recentDeskIds`)
│                   ├── Validation & Conditions: BFR1: Validate array of strings, max 15, sanitize whitespace | Pass: HTTP 200 persisted | Fail: HTTP 400 on invalid type
│                   └── 🗄️ [Master DB [Online/Offline]]₁․₃․₁․₁․₁: `database.json` (`settings.general`) + `localStorage`
│                        └── 🗄️ [Sub Master/Fact DB]₁․₃․₁․₁․₁․₂: `database.json` (`sessions_history[]`)
│                             └── 🗄️ [Transaction DB]₁․₃․₁․₁․₁․₁․₂: `database.json` (`logs[]` `SETTINGS_UPDATE`)
│
├── 💼 [BR]₂: Theme, Live Viewport, Scaling & Immersive Display
│    ├── 🖱️ [EL]₂․₁: Light / Dark & Accent Theme Switch
│    │    └── 🖥️ [FE]₂․₁․₁: `#ribbon-btn-theme` + `applyTheme(mode, accent, persist)`
│    │         ├── Validation & Conditions:
│    │         │    - FR1: Sync CSS variables across portal, active console, chat panel, inline modals, AND whiteboard default ink contrast
│    │         │    - Pass: Instant theme switch with zero reload & persisted preference | Fail: Default to `light` / valid accent
│    │         └── ⚙️ [BE]₂․₁․₁․₁: `PUT /api/settings` (`theme`)
│    │              └── 🗄️ [Master DB [Online/Offline]]₂․₁․₁․₁․₁: `database.json` (`settings.theme`) + `localStorage`
│    │                   └── 🗄️ [Sub Master/Fact DB]₂․₁․₁․₁․₁․₂: `models/database.json` (sync mirror)
│    │                        └── 🗄️ [Transaction DB]₂․₁․₁․₁․₁․₁․₂: `database.json` (`logs[]` `THEME_CHANGE`)
│    ├── 🖱️ [EL]₂․₂: Live Viewport & Unified Scaling (`SmartFit`/`1:1`/`Stretch`) + Coordinate Parity
│    │    └── 🖥️ [FE]₂․₂․₁: Single canonical `#remote-stream-canvas` + `#live-screen-video` (`index.html:568–569`; legacy duplicate lines `1216–1218` renamed) via `ViewportView.setFitMode('contain'|'actual'|'fill')`
│    │         ├── Validation & Conditions:
│    │         │    - FR1: Both `#ribbon-btn-orientation` and `#dock-btn-fit-toggle` share ONE `_viewportFitMode` SSOT
│    │         │    - FR2: `getCoords()` computes exact content box for `contain`, `actual`, AND `fill` (remove mislabeled `cover` crop) and emits `{ x, y, frameW, frameH }` on every mouse/wheel event (Rule 4)
│    │         │    - FR3: Guard `videoWidth === 0` / `canvas.width === 0` before first frame
│    │         │    - FR4: Attach `window.blur` anti-stuck modifier listener ONCE per app (never per element)
│    │         │    - Pass: Click lands on exact target pixel across all 3 modes | Fail: Out-of-bounds clamped `[0..frameW, 0..frameH]`
│    │         └── ⚙️ [BE]₂․₂․₁․₁: `POST /api/relay/input` (relay queue) / WebRTC `RTCDataChannel`
│    │              ├── Validation & Conditions: BFR1: Verify `sessionPermissions.control !== false` & numeric finite coordinates | Pass: Queued FIFO | Fail: HTTP 403/400 dropped
│    │              └── 🗄️ [Master DB [Online/Offline]]₂․₂․₁․₁․₁: In-memory `relayInputs` Map (per `targetId`)
│    │                   └── 🗄️ [Sub Master/Fact DB]₂․₂․₁․₁․₁․₂: `database.json` (`sessions_active[].permissions`)
│    │                        └── 🗄️ [Transaction DB]₂․₂․₁․₁․₁․₁․₂: `database.json` (`logs[]` capped telemetry)
│    ├── 🖱️ [EL]₂․₃: Fullscreen / Immersive Mode (`F11`)
│    │    └── 🖥️ [FE]₂․₃․₁: `#btn-toggle-fullscreen` (dead `#win-btn-maximize` removed) + Capture-phase `F11` handler + `fullscreenchange` listener
│    │         ├── Validation & Conditions:
│    │         │    - FR1: Call `document.documentElement.requestFullscreen()` (keeps Dock, Chat & Whiteboard visible — NOT canvas-only)
│    │         │    - FR2: Capture `F11` (`keyCode === 122`) before `bindCanvasInputInteractions` when NOT inside local `<input>/<textarea>`
│    │         │    - FR3: Never invoke blocking `window.prompt()` while Fullscreen active (prevents auto-exit)
│    │         │    - Pass: Icon & state stay synced across `F11` / `Esc` / button | Fail: Rejected promise caught silently with info toast
│    │         └── ⚙️ [BE]₂․₃․₁․₁: Client-only browser API (N/A server endpoint)
│    ├── 🖱️ [EL]₂․₄: Latency / Telemetry HUD
│    │    └── 🖥️ [FE]₂․₄․₁: `#ribbon-btn-latency`, `#footer-rtt`, `#footer-fps` bound to `systemModel.telemetry` SSOT
│    │         ├── Validation & Conditions:
│    │         │    - FR1: Remove hardcoded `'12 ms RTT'` / `'60 FPS'` fallbacks; display `'— ms'` / `'— FPS'` when idle/unmeasured
│    │         │    - FR2: Guard against divide-by-zero on bandwidth/FPS interval delta
│    │         │    - Pass: Matches live stream stats | Fail: Shows idle placeholder, never fake numbers
│    │         └── ⚙️ [BE]₂․₄․₁․₁: `GET /api/health/summary` + stream frame header timing
│    │              └── 🗄️ [Master DB [Online/Offline]]₂․₄․₁․₁․₁: `systemModel.telemetry` (runtime state)
│    │                   └── 🗄️ [Sub Master/Fact DB]₂․₄․₁․₁․₁․₂: `database.json` (`sessions_history[].stats`)
│    │                        └── 🗄️ [Transaction DB]₂․₄․₁․₁․₁․₁․₂: `database.json` (`logs[]` `TELEMETRY`)
│    ├── 🖱️ [EL]₂․₅: Refresh Stream / Keyframe Request
│    │    └── 🖥️ [FE]₂․₅․₁: `#ribbon-btn-refresh` (NEVER clicks `#btn-webrtc-share-screen`!)
│    │         ├── Validation & Conditions:
│    │         │    - FR1: 1-second click debounce; reset `lastFrameTimestamp = 0` (bypass HTTP `304` ETag cache!)
│    │         │    - FR2: Trigger 1 immediate frame pull respecting 1-in-flight backpressure
│    │         │    - Pass: Fresh frame rendered | Fail: Shows clear message if host keyframe command unsupported
│    │         └── ⚙️ [BE]₂․₅․₁․₁: NEW `POST /api/relay/keyframe` (queues `{ type: 'admin_cmd', cmd: 'request_keyframe' }`)
│    │              ├── External Host Dependency: `Native/5_Forms/MainForm.InputAndHost.cs` (`ExecuteAdminCommand`) must add `case "request_keyframe":` for native host parity
│    │              └── 🗄️ [Master DB [Online/Offline]]₂․₅․₁․₁․₁: In-memory `relayInputs` Map
│    │                   └── 🗄️ [Sub Master/Fact DB]₂․₅․₁․₁․₁․₂: `database.json` (`sessions_active[]`)
│    │                        └── 🗄️ [Transaction DB]₂․₅․₁․₁․₁․₁․₂: `database.json` (`logs[]` `STREAM_REFRESH`)
│    └── 🖱️ [EL]₂․₆: Monitor Switch (`1` / `N` / `All` pending host support)
│         └── 🖥️ [FE]₂․₆․₁: `#ribbon-btn-monitors`, `#dock-btn-monitor`, `#stream-monitor-select`
│              ├── Validation & Conditions:
│              │    - FR1: Sync cycle strictly with `#stream-monitor-select` options; disable toggle cleanly on 1-monitor host
│              │    - FR2: Gate `All (-1)` option until Native host `SetActiveHostMonitorIndex` accepts `-1` (prevents `"Display 0"` bug)
│              │    - Pass: Badge & toast match active host display | Fail: HTTP error surfaces error toast without mutating badge
│              └── ⚙️ [BE]₂․₆․₁․₁: `POST /api/relay/monitors/switch` (`server-controller.js:1610`)
│                   ├── Validation & Conditions: BFR1: Validate integer `monitorIndex >= 0` (or `-1` once native enabled) AND **push `{ type: 'admin_cmd', cmd: 'switch_monitor:' + monitorIndex }` into `relayInputs`**
│                   └── 🗄️ [Master DB [Online/Offline]]₂․₆․₁․₁․₁: In-memory `relayMonitors` & `relayInputs` Maps
│                        └── 🗄️ [Sub Master/Fact DB]₂․₆․₁․₁․₁․₂: `database.json` (`settings.display.monitors`)
│                             └── 🗄️ [Transaction DB]₂․₆․₁․₁․₁․₁․₂: `database.json` (`logs[]` `MONITOR_SWITCH`)
│
├── 💼 [BR]₃: Collaboration, Permissions & Favorites
│    ├── 🖱️ [EL]₃․₁: Bi-Directional Clipboard Sync
│    │    └── 🖥️ [FE]₃․₁․₁: `#ribbon-btn-clipboard`, `#dock-btn-clipboard`, `#btn-toggle-clipboard`
│    │         ├── Validation & Conditions:
│    │         │    - FR1: Require active session & `sessionPermissions.clipboard !== false`
│    │         │    - FR2: Remove catch-all fake `'Clipboard Synced'` toast; distinguish `403` (revoked), `204` (empty), non-HTTPS permission error, and network failure
│    │         │    - Pass: Push/pull verified via SHA-256 echo suppression | Fail: Explicit warning/error toast
│    │         └── ⚙️ [BE]₃․₁․₁․₁: `POST/GET /api/relay/clipboard` (`server-controller.js:1529,1568`)
│    │              ├── Validation & Conditions:
│    │              │    - BFR1: Fix `GET` to use `.slice().reverse().find(...)` (newest active session — closes oldest-session permission bypass!)
│    │              │    - BFR2: Gate `x-test-harness` bypass behind `process.env.NODE_ENV === 'test'` only
│    │              └── 🗄️ [Master DB [Online/Offline]]₃․₁․₁․₁․₁: In-memory `relayClipboard` Map (60s TTL, SHA-256 hash)
│    │                   └── 🗄️ [Sub Master/Fact DB]₃․₁․₁․₁․₁․₂: `database.json` (`sessions_active[].permissions.clipboard`)
│    │                        └── 🗄️ [Transaction DB]₃․₁․₁․₁․₁․₁․₂: `database.json` (`logs[]` `CLIPBOARD` — payload masked per `SEC-10`)
│    ├── 🖱️ [EL]₃․₂: In-Session Chat (Bidirectional Sync)
│    │    └── 🖥️ [FE]₃․₂․₁: `#ribbon-btn-chat`, `#in-session-chat-panel`, `startChatSyncLoop()`
│    │         ├── Validation & Conditions:
│    │         │    - FR1: Send `{ senderId: getLocalDeviceId(), text }` (align with server contract)
│    │         │    - FR2: Read **`data.data`** (fix `data.messages` bug!) and deduplicate by **`msg.id`** (not array index!)
│    │         │    - FR3: Filter self-echo using `m.senderId === myDeskId` (never hardcoded `'Operator'`); render via `textContent` (XSS-safe)
│    │         │    - FR4: Surface POST failures inline & stop polling cleanly on disconnect
│    │         │    - Pass: Two-way messages appear once with correct sender | Fail: Failed send flagged with retry indicator
│    │         └── ⚙️ [BE]₃․₂․₁․₁: `GET/POST /api/chat/:sessionId` (`server-controller.js:448,454`)
│    │              ├── Validation & Conditions: BFR1: Accept `senderId || sender || 'OPERATOR'`; require non-empty trimmed `text` | Pass: Returns `{ success: true, data: msg }` | Fail: HTTP 400
│    │              └── 🗄️ [Master DB [Online/Offline]]₃․₂․₁․₁․₁: `database.json` (`chat_messages[]`)
│    │                   └── 🗄️ [Sub Master/Fact DB]₃․₂․₁․₁․₁․₂: `database.json` (`sessions_active[]`)
│    │                        └── 🗄️ [Transaction DB]₃․₂․₁․₁․₁․₁․₂: `database.json` (`logs[]` `CHAT_MESSAGE`)
│    ├── 🖱️ [EL]₃․₃: Whiteboard Annotation Pen
│    │    └── 🖥️ [FE]₃․₃․₁: `#ribbon-btn-whiteboard` + `<canvas id="whiteboard-overlay-canvas">` + Invite Modal icon parity (`perm-draw` → **`perm-whiteboard`** in `app.js:2099`!)
│    │         ├── Validation & Conditions:
│    │         │    - FR1: Gate on `sessionPermissions.whiteboard !== false` (add `incoming-perm-whiteboard` checkbox in consent modal)
│    │         │    - FR2: Toggle `pointer-events: none` (off) ↔ `auto` (on); gate `bindCanvasInputInteractions` with `if (this._whiteboardEnabled) return;` & release held modifiers on activate
│    │         │    - FR3: Store strokes in normalized `0..1` coordinates, redraw on `ResizeObserver`, use theme-contrast ink
│    │         │    - FR4: Auto-clear strokes & disable overlay on deactivate and on disconnect
│    │         │    - Pass: Smooth drawing with zero accidental remote clicks | Fail: Clean teardown if permission revoked
│    │         └── ⚙️ [BE]₃․₃․₁․₁: WebRTC DataChannel / optional `relayInputs` normalized stroke events (local overlay works standalone)
│    │              └── 🗄️ [Master DB [Online/Offline]]₃․₃․₁․₁․₁: Runtime stroke buffer (cleared on close) + `sessions_active[].permissions.whiteboard`
│    │                   └── 🗄️ [Sub Master/Fact DB]₃․₃․₁․₁․₁․₂: `database.json` (`permission_profiles[]`)
│    │                        └── 🗄️ [Transaction DB]₃․₃․₁․₁․₁․₁․₂: `database.json` (`logs[]` `WHITEBOARD_TOGGLE`)
│    └── 🖱️ [EL]₃․₄: Add to Favorites / Address Book
│         └── 🖥️ [FE]₃․₄․₁: `#ribbon-btn-favorite` + non-blocking inline modal (replaces blocking `prompt()` to protect Fullscreen!)
│              ├── Validation & Conditions:
│              │    - FR1: Validate non-empty target ID & name; handle `!res.ok` with error toast
│              │    - FR2: Detect duplicate `remoteId` before `POST` (offer update or info notice)
│              │    - Pass: Contact saved without exiting Fullscreen | Fail: Error message preserved in modal
│              └── ⚙️ [BE]₃․₄․₁․₁: `GET/POST /api/contacts` (`server-controller.js:338,343`)
│                   ├── Validation & Conditions: BFR1: `validateBody(['name', 'remoteId'])` + duplicate check | Pass: HTTP 200 persisted | Fail: HTTP 400/409
│                   └── 🗄️ [Master DB [Online/Offline]]₃․₄․₁․₁․₁: `database.json` (`contacts[]`)
│                        └── 🗄️ [Sub Master/Fact DB]₃․₄․₁․₁․₁․₂: `database.json` (`groups[]` member count)
│                             └── 🗄️ [Transaction DB]₃․₄․₁․₁․₁․₁․₂: `database.json` (`logs[]` `CONTACT_SAVED`)
│
└── 💼 [BR]₄: Session Options, Clean Disconnect & Closed-Loop Sync (`End → Start`)
     ├── 🖱️ [EL]₄․₁: Session Options Drawer, `SAS_CAD` & Clean Disconnect
     │    └── 🖥️ [FE]₄․₁․₁: `#disconnect-session-btn`, `#drawer-btn-disconnect`, `#ribbon-btn-sas`, `returnToConnectScreen()`
     │         ├── Validation & Conditions:
     │         │    - FR1: `_isDisconnecting` re-entrancy guard (prevents double-fire from `returnToConnectScreen` → button click)
     │         │    - FR2: Strict teardown order: **(1)** disable input + release all modifiers (`Shift/Ctrl/Alt/Meta`) → **(2)** clear & disable Whiteboard → **(3)** `stopChatSyncLoop()` + `stopRemoteStreamLoop()` + stop audio + stop lease renewal → **(4)** non-blocking comment option → **(5)** async `/api/relay/disconnect` + `ModularSessionController.terminate()` → **(6)** return to clean Start portal
     │         │    - FR3: Separate `#drawer-link-portal` from silent disconnect; hide/disable Web-excluded stubs (`#drawer-link-fleet`, `#drawer-link-logs`)
     │         │    - FR4: Fix `SAS_CAD` → `'cad'` (`app.js:3825,4046`) to match Native `MainForm.InputAndHost.cs:948`
     │         │    - FR5: Correct misleading toast `"Secondary workstation locked."` → `"Remote session closed cleanly."`
     │         │    - Pass: Re-connecting immediately starts a clean session with zero stuck keys/overlays | Fail: Finally block resets UI & `_isDisconnecting = false`
     │         └── ⚙️ [BE]₄․₁․₁․₁: `POST /api/relay/disconnect` + `POST /api/signaling/terminate` + `PUT /api/sessions/:id`
     │              ├── Validation & Conditions: BFR1: Mark session `TERMINATED`, move `sessions_active` → `sessions_history`, release signaling & security lease | Pass: HTTP 200 idempotent | Fail: Clean up stale session even if already closed
     │              └── 🗄️ [Master DB [Online/Offline]]₄․₁․₁․₁․₁: `database.json` (`sessions[]`, `sessions_active[]`)
     │                   └── 🗄️ [Sub Master/Fact DB]₄․₁․₁․₁․₁․₂: `database.json` (`sessions_history[]`)
     │                        └── 🗄️ [Transaction DB]₄․₁․₁․₁․₁․₁․₂: `database.json` (`logs[]` `SESSION_TERMINATED`)
     └── 🖱️ [EL]₄․₂: OOPS/MVC Model & Registry Integrity
          ├── 🖥️ [FE]₄․₂․₁: Consolidate `LocalSystemModel`/`SystemSettingsModel` (`models/frontend-models.js`) as SSOT (NEVER overwrite with thinner `SettingsModel`/`SystemModel`; expose aliases) + unified `iceServers`
          └── ⚙️ [BE]₄․₂․₁․₁: `GET /api/system/tier-features` (`routes/system-health-routes.js`) reading `config/tier-features-registry.json` with per-tier `webStatus` vs `miniStatus` vs `deskStatus`
               └── 🗄️ [Master DB [Online/Offline]]₄․₂․₁․₁․₁: `config/tier-features-registry.json`
                    └── 🗄️ [Sub Master/Fact DB]₄․₂․₁․₁․₁․₂: `requirement/PRODUCT_LAUNCH_3TIER_MATRIX.md`
                         └── 🗄️ [Transaction DB]₄․₂․₁․₁․₁․₁․₂: `requirement/remote_access_master_issue_registry.md`
```

### 6.2 Conflict Mitigation & Chronological HITL SOP (Sequential + Parallel)

| Wave | Mode | Actions | Conflict / Safety Gate |
|---|---|---|---|
| **Wave 0** | **Sequential (First)** | Rename legacy duplicate IDs (`index.html:1216–1218`; keep `568–569`); unify Model SSOT (keep `SystemSettingsModel` superset + alias); fix `ViewportView` default `canvasId = 'remote-stream-canvas'`. | **C1 & C2:** Prevents boot crash (`fetchFromAPI`) and protects live viewport. |
| **Wave 1** | **Parallel FE / BE** | **BE:** `GET /api/relay/clipboard` newest-session + env-gate `x-test-harness`, enqueue `switch_monitor:<idx>`, add `POST /api/relay/keyframe`, normalize `/api/chat/:sessionId`. **FE:** `getCoords()` for `contain`/`actual`/`fill` + `frameW`/`frameH`, single `window.blur`, `validateTargetNotSelf()`, `SAS_CAD` → `cad`, `perm-draw` → `perm-whiteboard`. | **C3 & Rule 4:** Coordinate parity lands BEFORE scaling UI changes. |
| **Wave 2** | **Parallel Lanes A–E** | **A:** Scaling + `F11` capture + `fullscreenchange`. **B:** Refresh (`lastFrameTimestamp = 0`, 1s debounce, `/api/relay/keyframe`) + Monitor sync. **C:** Chat (`data.data`, `senderId`, `msg.id` dedup). **D:** Clipboard honest errors + Telemetry SSOT. **E:** Favorites inline modal + Desk ID LRU memory + Theme contrast. | **C5 & C6:** Eliminates `prompt()` fullscreen exit and `304` cache masking. |
| **Wave 3** | **Sequential** | **3A:** Whiteboard overlay (`pointer-events` gate, `ResizeObserver`, auto-clear). **3B:** Clean `disconnectSession()` (`_isDisconnecting`, strict teardown order, `ModularSessionController.terminate()`, drawer stub cleanup, toast copy). | **C4:** Prevents drawing from clicking remote OS and guarantees clean `End → Start`. |
| **Wave 4** | **Sequential (HITL Gate)** | Update `config/tier-features-registry.json` (`webStatus` split); run `node --check` on modified JS; Operator JEET executes manual HITL verification across all 13 Core Web features before merge/release. | **Zero Regression Gate:** Safe removal only after call-site grep = 0. |

### 6.3 Safe Redundant / Dead Code Removal Checklist (Zero Broken Callers)
- Rename (do not break references) legacy duplicate `#remote-stream-canvas` / `#live-screen-video` at `index.html:1216–1218`.
- Remove dead `#win-btn-maximize` listener (`app.js:2679`).
- Deduplicate `window.blur` stacking (`app.js:5347`) via single app-level flag.
- Replace duplicate inline anti-mirror checks (`app.js:2994`, `app.js:4067`) with single `validateTargetNotSelf()`.
- Replace `models/system-model.js` & `models/settings-model.js` duplication with thin backward-compat proxies forwarding to `LocalSystemModel` / `SystemSettingsModel`.
- Hide or route dead stub links `#drawer-link-fleet`, `#drawer-link-logs` (`app.js:2659–2666`).
- Remove hardcoded `'12 ms RTT'` / `'60 FPS'` fallbacks (`app.js:2761–2762`) and fake `'Clipboard Synced'` catch-all toast (`app.js:6439`).

---

## 7. Mini Desk (Standard) + Web Parity Core Features REA/RCA, Remediation Matrix & Coordinate Tree (2026-12-20)

> **Scope:** Strictly **Tier 2 `jDroid-X Mini (Standard)` Compact Native Widget** (`Native/5_Forms/MiniDeskForm.cs`, shared `MainForm*.cs`, `DeskSessionToolbarBuilder.cs`, `DatabaseContext.cs`, `NativeDataModels.cs`) and its **Tier 1 `Web (Lite)`** parity boundary (`app.js`, `models/db-context.js`, `models/settings-model.js`, `controllers/server-controller.js`, `config/tier-features-registry.json`).
> **Audit Finding:** **14 concrete defects / missing OOPS-MVC links** (`5 RED / 7 AMBER / 2 UI-DRIFT`). `config/tier-features-registry.json` currently reports false-green `"status": "verified"` for `block_input_on/off`, `request_keyframe`, `switch_monitor:-1/3`, `Session Recording`, `Whiteboard`, and Mini `Loopback Shield`.

### 7.1 REA / RCA Defect, Gap & Expected Solution Matrix (`MINI-01` → `MINI-14`)

| ID | Sev | Area / Feature | Exact Evidence (File:Line) | Root Cause | Expected Solution |
|---|:---:|---|---|---|---|
| **MINI-01** | **RED** | Passcode Handshake | `MainForm.cs:1172–1177` → `MainForm.ConsoleView.cs:1548–1583` | `InitiateRemoteConnection()` writes `connectedTargetDesktop.Passcode`, then calls `ToggleSessionConnection()` (`directTarget = null`) which overwrites `connectedTargetDesktop` with a match or `new SimulatorDesktop { Passcode = "" }`. `X-Passcode` header (`MainForm.InputAndHost.cs:2114,2252,2326`) never sends the user-entered passcode. | Pass `overridePasscode` directly into `ToggleSessionConnection(directTarget, overridePasscode)` and assign it **after** `connectedTargetDesktop` resolution (clear stale passcode when `null`). |
| **MINI-02** | **RED** | Block / Unblock Remote Input | `MainForm.ConsoleView.cs:1134–1144` → `MainForm.InputAndHost.cs:954` | Client dispatches `"block_input_on"` / `"block_input_off"`, but host `ExecuteAdminCommand()` only implements `case "block_input":` (toggle). Explicit commands are silently dropped. Also overwrites `btnBlock.Text` on a `32px` Mini button with `"🔓 Unblock Input"` and forces dark bg `rgb(30,41,59)` in Light Theme. | Add `case "block_input_on":` and `case "block_input_off":` (explicit boolean state, keep `block_input` as legacy adapter) in `ExecuteAdminCommand()`; keep compact icon when `btn.Width <= 44` and style via `DeskSessionToolbarBuilder.StyleColorfulActionButton()`. |
| **MINI-03** | **RED** | Session Recording (`PRO`) | `MainForm.cs:1431–1450` | `ToggleSessionRecording()` creates an empty folder `activeRecordingFolder` and shows a toast, but **zero code anywhere writes frames or video files** to it. | Hook throttled frame writer (+ `manifest.json` metadata / optional FFmpeg encode) into the frame receive loop gated by `isRecordingSession && !string.IsNullOrEmpty(activeRecordingFolder)`. Mark `partial_stub` in `tier-features-registry.json` until live. |
| **MINI-04** | **RED** | Whiteboard Annotation Pen | `MainForm.cs:1299,1420–1429` & `MiniDeskForm.cs:1504–1598` | `ToggleWhiteboard()` toggles `isWhiteboardActive` and clears `WhiteboardStrokes`, but neither `MiniDeskForm` nor `MainForm` captures mouse strokes or paints `WhiteboardStrokes` on canvas. | Intercept `MouseDown`/`MouseMove`/`MouseUp` when `IsWhiteboardActive` (suppress remote click dispatch), store normalized `0..1` stroke points in `WhiteboardStrokes`, render overlay in `RemoteCanvas_Paint` / `ViewportCanvas_Paint`, and auto-clear on deactivate/disconnect. |
| **MINI-05** | **RED** | Monitor Switch (`All`) & Keyframe | `MainForm.cs:285–288,1485–1490` & `server-controller.js:1649–1657` | `SwitchActiveDisplay()` cycles `0→1→2→3` (`3` = `All`), Web sends `-1` (`All`) and `request_keyframe`. `SetActiveHostMonitorIndex()` only accepts `0 <= idx < Screen.AllScreens.Length`, silently dropping `3` and `-1`. `ExecuteAdminCommand()` lacks `case "request_keyframe":`. | Map `-1` (and `3` when `>= Screen.AllScreens.Length`) to combined `SystemInformation.VirtualScreen` capture; add `case "request_keyframe":` to wake host daemon and push immediate full frame. |
| **MINI-06** | **AMBER** | Shared Toolbar SSOT Bypass | `DeskSessionToolbarBuilder.cs:123–273`, `MiniDeskForm.cs:66–80,800–862`, `MainForm.ConsoleView.cs:971–1009` | `GetCanonicalActions()` exists with `TierCapability.Web/Mini/Desk`, yet **neither form calls it**. Both forms hand-build duplicate button arrays, causing icon order, width, and text-clipping drift. | Drive both `MiniDeskForm.BuildMiniUi()` (`MinTier <= Mini`) and `MainForm.BuildFloatingSessionToolbar()` (`MinTier <= Desk`) directly from `DeskSessionToolbarBuilder.GetCanonicalActions()`. |
| **MINI-07** | **AMBER** | Stale `DatabaseContext` & Double LRU Write | `MiniDeskForm.cs:1216,1655` & `MainForm.cs:1171` | Clicking `btnRecentDeskIds` instantiates `new DatabaseContext()` from disk; because `RecordRecentDeskId()` debounces `ScheduleSave()` by `2500ms`, recent connections are invisible for 2.5s. `TriggerConnect()` and `InitiateRemoteConnection()` both call `RecordRecentDeskId()`. | Expose `mainForm.ShowRecentDeskIdsMenu(anchor, onSelect)` using the single shared `mainForm.db`; remove duplicate `RecordRecentDeskId()` call in `MiniDeskForm.TriggerConnect()`. |
| **MINI-08** | **AMBER** | Incoming Consent Blind Spot & Event Leak | `MiniDeskForm.cs:119,168–179` & `MainForm.cs:1348–1352` | `EmbeddedRelayServer.OnViewerActivity += ...` is never unsubscribed on close/dispose. `HandleIncomingViewerActivity()` returns early when `!ownerForm.Visible`, so untrusted viewers connecting while Mini is hidden to tray never trigger a consent prompt. Field `activeMiniIncomingDialog` is unused dead code. | Store handler delegate and unsubscribe in `OnFormClosed`; restore/surface `TopMost` consent dialog when Mini is in tray for untrusted viewers; remove unused `activeMiniIncomingDialog` field. |
| **MINI-09** | **AMBER** | Duplicate Clipboard Sync Methods | `MainForm.cs:1620` vs `MainForm.ConsoleView.cs:1100` | Mini invokes `SynchronizeClipboardNow()` (image+text, no `lastLocalClipboardText` echo guard, no toast); Full Desk invokes `SyncLocalClipboardToRemote()` (text-only, echo guard, toast). | Consolidate into single `SynchronizeClipboardNow(bool silent = false)` handling text+image with `lastLocalClipboardText` / hash echo suppression and toast feedback; forward `SyncLocalClipboardToRemote()` to it. |
| **MINI-10** | **AMBER** | Fragmented ID Formatters & Anti-Mirror | `DeskSessionToolbarBuilder.cs:33–77`, `MainForm.ConsoleView.cs:198–212,1528–1546`, `app.js:354–365,3239–3285` | Three native ID formatters and two anti-mirror checks exist; `MainForm.ToggleSessionConnection()` does not block loopback (`localhost`/`127.0.0.1`/`::1`) like Web `validateTargetNotSelf()`. | Standardize all native validation/formatting/anti-mirror (including loopback check) on `DeskSessionToolbarBuilder.ValidateAndNormalizeTargetDeskId()`. |
| **MINI-11** | **AMBER** | `OpenRemoteFileManager()` Dual Windows | `MainForm.ConsoleView.cs:1146–1155` | Clicking `🗄️` in Mini calls `ShowFullConsole()` without hiding `MiniDeskForm`, leaving both windows visible simultaneously. | Hide `ActiveMiniForm` (or return cleanly via `OpenFullDeskDetails()` contract) when switching to Full Desk File Transfer workspace. |
| **MINI-12** | **AMBER** | Missing Refresh / Keyframe Button in Mini | `MiniDeskForm.cs:826–863`, `DeskSessionToolbarBuilder.cs:123–273` | `Refresh Stream / Request Keyframe` (`🔄`) is marked `mini: true` and `"verified"` in `tier-features-registry.json`, yet absent from both `DeskSessionToolbarBuilder` and `MiniDeskForm`. | Add `refresh_keyframe` (`🔄`, `MinTier = TierCapability.Web`) to `DeskSessionToolbarBuilder.GetCanonicalActions()` wired to `MainForm.RequestStreamRefresh()`. |
| **MINI-13** | **AMBER** | Mini UI State Drift, Hardcodes & Loopback Shield | `MiniDeskForm.cs:247–359,397–399,921,1026,1036,1292,1504–1551,1582,1725,1853–1959` | (a) `btnConnect` flips between `"🔗 Connect & Control Screen →"` (Amber) and `"⚡ Connect"` (Emerald) every 500ms; (b) hardcoded passcode fallback `"859-542"` and static `lblMyPassBadge`; (c) `"🛡 UAC Ready"` shown even when unelevated & Welcome pill advertises UAC in Tier 2; (d) `lblMyDeskStatus` never resets from `"Active"` to `"Ready"`; (e) `ApplyTheme()` omits `btnRecentDeskIds`; (f) mobile/tablet toolbar heights sized for 14 icons instead of 17 visible (`~712px` wide); (g) dead `RemoteCanvas_MouseClick`; (h) `RemoteCanvas_Paint` never renders `isLiveScreenMirror` Loopback Shield overlay (only `MainForm.ViewportCanvas_Paint` does!). | (a) Single constant label/color helper; (b) remove `"859-542"` fallback & refresh `lblMyPassBadge` in `UpdateLiveState()`; (c) bind `lblThisUacBadge` to `IsRunningElevated()` & update Mini pill text; (d) reset `lblMyDeskStatus` when idle; (e) theme `btnRecentDeskIds`; (f) compute wrapped height dynamically from icon count; (g) remove dead `RemoteCanvas_MouseClick`; (h) render Loopback Shield overlay in `MiniDeskForm.RemoteCanvas_Paint` via shared helper on `MainForm`. |
| **MINI-14** | **AMBER** | C# ↔ Node.js Schema Drift & Registry Truth | `models/db-context.js:55–156`, `NativeDataModels.cs:457–632`, `app.js:6444`, `config/tier-features-registry.json` | Node `db-context.js` omits `lastConnectedDeskId`, `recentDeskIds`, `deletedWorkstations`, `unattendedAccess`, `autoAcceptTrustedPeers`, `trustedViewerIds`, `keyDedupMs`, `connectTimeoutSeconds`, `cloudMaxWidthPx`, `cloudJpegQuality`. Web `hydrateSettingsStudio()` only pulls `recentDeskIds` when `localStorage` is empty (no merge with Native IDs). Registry falsely marks stubbed/broken items `"verified"`. | Align `models/db-context.js` defaults with `NativeDataModels.cs`; merge-dedupe `localStorage` and server `recentDeskIds` (capped 15); update `config/tier-features-registry.json` `miniStatus`/`webStatus` to truthful `verified` / `partial_host_dep` / `bug_open` / `stub`. |

### 7.2 Coordinate Tree (`ROOT ⊃ BR ⊃ EL ⊃ FE ⊃ BE ⊃ DB`) — Mini Desk (Standard) + Web Parity Master Plan

```text
ROOT: jDroid-X Mini (Standard) COMPACT NATIVE WIDGET & WEB PARITY MASTER PLAN
│
├── 💼 [BR]₁: Identity, Recent Desk ID Memory & Anti-Mirror Guard (Pre-Connect Portal)
│    ├── 🖱️ [EL]₁․₁: Own 9-Digit Desk ID (`XXX-XXX-XXX`), One-Time Passcode & Copy (`MINI-13`)
│    │    ├── 🖥️ [FE]₁․₁․₁: `MiniDeskForm.lblMyDeskId`, `btnCopyMyId`, `btnEditDeskId`, `lblMyPassBadge`, `btnInvitePartner`, `btnDownloadExe`, `btnOpenWeb`, `lblThisUacBadge` (FR1: zero hardcoded `"859-542"`, refresh passcode in `UpdateLiveState()`, bind UAC badge to `IsRunningElevated()`; FR2: non-blocking copy confirmation in `lblFooterStatus`; Pass: ID & passcode match `CurrentHostDesktop` and copy cleanly | Fail: placeholder `"---"` blocks copy with status notice)
│    │    │    ├── ⚙️ [BE]₁․₁․₁․₁: `DeskIdentityService.Instance` + `MainForm.BuildPartnerInviteLink()` / `GetDownloadExeUrl()` / `GetWebConsoleUrl()` (BFR1: deterministic hardware-bound ID & dynamic `tunnelPort`/`customDomain` from settings; Pass: valid URLs & ID | Fail: fallback to `desk.jdroid-x.com` / `localhost:7700`)
│    │    │    │    └── 🗄️ [Master DB [Online/Offline]]₁․₁․₁․₁․₁: `local_desk_identity.json` + `database.json` (`settings.connection`)
│    │    │    │         └── 🗄️ [Sub Master/Fact DB]₁․₁․₁․₁․₁․₂: `database.json` (`clients[]` identity registry)
│    │    │    │              └── 🗄️ [Transaction DB]₁․₁․₁․₁․₁․₁․₂: `logs[]` (`IDENTITY_BIND` / `INVITE_COPIED`)
│    │    │    └── ⚙️ [BE]₁․₁․₁․₂: `GET /api/system/info` + `services/desk-identity-service.js` (Web parity ID binding; BFR1: match `os.hostname()`; Pass: HTTP 200 | Fail: deterministic fallback)
│    │    └── 🖥️ [FE]₁․₁․₂: `lblMyDeskStatus` Live Host Presence Indicator (FR1: transitions `Ready` ↔ `Active (Serving Remote Client)` ↔ `Ready` on disconnect; Pass: resets on disconnect | Fail: stuck `"Active"` state flagged by `MINI-13`)
│    ├── 🖱️ [EL]₁․₂: Partner Desk ID Input, Validation, Loopback Guard & LAN Presence (`MINI-10`, `MINI-01`)
│    │    ├── 🖥️ [FE]₁․₂․₁: `txtRemoteDeskCode`, `txtRemotePass`, `btnConnect` (FR1: single canonical label/color helper; FR2: validate via `DeskSessionToolbarBuilder.ValidateAndNormalizeTargetDeskId()` blocking empty/non-9-digit/self/loopback; FR3: live LAN presence & near-match suggestion; Pass: valid target connects with passcode preserved | Fail: self/loopback/invalid blocked before network call)
│    │    │    ├── ⚙️ [BE]₁․₂․₁․₁: `MainForm.InitiateRemoteConnection(targetId, keepMiniActive, passcode)` → `ToggleSessionConnection(directTarget, overridePasscode)` (BFR1: preserve `overridePasscode` AFTER resolving `connectedTargetDesktop`; BFR2: inject `X-Passcode` header; Pass: host receives exact passcode | Fail: stale/wiped passcode flagged by `MINI-01`)
│    │    │    │    └── 🗄️ [Master DB [Online/Offline]]₁․₂․₁․₁․₁: `RelaySessionController` 6-route registry + `settings.connection`
│    │    │    │         └── 🗄️ [Sub Master/Fact DB]₁․₂․₁․₁․₁․₂: `database.json` (`sessions_active[]`)
│    │    │    │              └── 🗄️ [Transaction DB]₁․₂․₁․₁․₁․₁․₂: `logs[]` (`SESSION_CONNECT_ATTEMPT`)
│    │    │    └── ⚙️ [BE]₁․₂․₁․₂: `LanDiscoveryEngine` (UDP `8089`) + `MainForm.IsPartnerOnlineOnLan()` / `FindNearMatchOnlineDesk()` (BFR1: Hamming distance ≤ 2 suggestion; Pass: online desk turns green | Fail: offline shows waiting hint)
│    └── 🖱️ [EL]₁․₃: 9-Digit Desk ID Memory (LRU Recent History, Max 15) (`MINI-07`, `MINI-14`)
│         └── 🖥️ [FE]₁․₃․₁: `MiniDeskForm.btnRecentDeskIds` (themed in `ApplyTheme()`) + Web `#target-id-input` datalist (FR1: read from shared `mainForm.db`, NOT `new DatabaseContext()`; FR2: call `RecordRecentDeskId()` once per connect; FR3: Web merges server + `localStorage` `jdx_recent_desk_ids` deduped max 15; Pass: immediate visibility after connect & restart | Fail: stale 2.5s debounce read flagged by `MINI-07`)
│              └── ⚙️ [BE]₁․₃․₁․₁: `DatabaseContext.RecordRecentDeskId()` / `GetRecentDeskIds()` + `GET/PUT /api/settings` (BFR1: dedupe 9-digit normalized, prepend index `0`, cap `15`; Pass: persisted atomically | Fail: malformed entry ignored)
│                   └── 🗄️ [Master DB [Online/Offline]]₁․₃․₁․₁․₁: `database.json` (`settings.general.lastConnectedDeskId`, `recentDeskIds[]`) + Web `localStorage`
│                        └── 🗄️ [Sub Master/Fact DB]₁․₃․₁․₁․₁․₂: `database.json` (`sessions_history[]` fallback)
│                             └── 🗄️ [Transaction DB]₁․₃․₁․₁․₁․₁․₂: `logs[]` (`RECENT_DESK_RECORDED`)
│
├── 💼 [BR]₂: Responsive Compact Shell, Theme Engine, Viewport & Display Controls
│    ├── 🖱️ [EL]₂․₁: Multi-Device Responsive Breakpoints & Dynamic Toolbar Reflow (`MINI-13`)
│    │    └── 🖥️ [FE]₂․₁․₁: `MiniDeskForm.ApplyResponsiveLayout()` (FR1: breakpoints from `settings.display` `<520px` Mobile, `520–767px` Tablet, `>=768px` Desktop; FR2: compute wrapped `pnlActionIcons.Height` dynamically from actual button count; Pass: zero clipped/overlapping buttons at `360px`, `640px`, `768px`, `1024px`, `1440px` | Fail: hardcoded 14-icon height clips 17 visible icons)
│    │         └── ⚙️ [BE]₂․₁․₁․₁: `DatabaseContext.Settings.display` (`mobileBreakpointPx`, `tabletBreakpointPx`)
│    │              └── 🗄️ [Master DB [Online/Offline]]₂․₁․₁․₁․₁: `database.json` (`settings.display`)
│    │                   └── 🗄️ [Sub Master/Fact DB]₂․₁․₁․₁․₁․₂: `models/db-context.js` (sync schema mirror)
│    │                        └── 🗄️ [Transaction DB]₂․₁․₁․₁․₁․₁․₂: `logs[]` (`LAYOUT_RESIZE_DIAG`)
│    ├── 🖱️ [EL]₂․₂: Light/Dark Toggle & 6-Swatch Accent Theme Rail (`MINI-13`)
│    │    └── 🖥️ [FE]₂․₂․₁: `btnHeaderTheme` + `pnlCenterThemeRail` + `ApplyTheme()` (FR1: repaint ALL controls including `btnRecentDeskIds`, toolbar badges, and canvas overlays; Pass: contrast ≥ 4.5:1 across all 6 themes | Fail: stale un-themed control)
│    │         └── ⚙️ [BE]₂․₂․₁․₁: `MainForm.SetAndPersistTheme()` → `ThemePalette.SetTheme()` + `PUT /api/settings`
│    │              └── 🗄️ [Master DB [Online/Offline]]₂․₂․₁․₁․₁: `database.json` (`settings.theme`)
│    │                   └── 🗄️ [Sub Master/Fact DB]₂․₂․₁․₁․₁․₂: `models/database.json`
│    │                        └── 🗄️ [Transaction DB]₂․₂․₁․₁․₁․₁․₂: `logs[]` (`THEME_CHANGE`)
│    ├── 🖱️ [EL]₂․₃: Double-Buffered Viewport, Scaling (`SmartFit`/`1:1`/`Stretch`), Fullscreen (`F11`) & Loopback Shield (`MINI-13`)
│    │    └── 🖥️ [FE]₂․₃․₁: `DoubleBufferedCanvas` (`RemoteCanvas_Paint` + `ProcessCmdKey` + mouse/wheel handlers; remove dead `RemoteCanvas_MouseClick`) + `ActionToggleFullScreen()` (FR1: paint formula matches `MapCanvasToRemote` with `frameW`/`frameH` per Rule 4; FR2: render `isLiveScreenMirror` Loopback Shield overlay inside Mini canvas; FR3: intercept mouse for Whiteboard when active; Pass: pixel-accurate clicks & Shield visible | Fail: Shield invisible in Mini flagged by `MINI-13`)
│    │         └── ⚙️ [BE]₂․₃․₁․₁: `MainForm.MapCanvasToRemote()` + `DispatchRemoteMouse*` / `DispatchRemoteKey()` + `SendRemoteInput()` (FIFO queue, `25ms` key dedup)
│    │              └── 🗄️ [Master DB [Online/Offline]]₂․₃․₁․₁․₁: In-memory `inputSendQueue` / `relayInputs` Map
│    │                   └── 🗄️ [Sub Master/Fact DB]₂․₃․₁․₁․₁․₂: `database.json` (`settings.access.keyDedupMs`, `settings.display.viewMode`)
│    │                        └── 🗄️ [Transaction DB]₂․₃․₁․₁․₁․₁․₂: `logs[]` (`INPUT_DISPATCH` capped)
│    └── 🖱️ [EL]₂․₄: Monitor Switch (`1`/`2`/`3`/`All`) & Stream Refresh / Keyframe (`MINI-05`, `MINI-12`)
│         └── 🖥️ [FE]₂․₄․₁: `btnDisplay` (`🖵`) + new `btnRefresh` (`🔄`, `MinTier = Web`) from `DeskSessionToolbarBuilder` (FR1: refresh resets frame timestamp & queues `request_keyframe` with 1s debounce; Pass: fresh frame & combined virtual screen works | Fail: `All (-1/3)` or `request_keyframe` ignored flagged by `MINI-05`)
│              └── ⚙️ [BE]₂․₄․₁․₁: `MainForm.SetActiveHostMonitorIndex(int idx)` + `ExecuteAdminCommand("request_keyframe")` + `POST /api/relay/keyframe` (BFR1: accept `-1`/`3` → `SystemInformation.VirtualScreen`; BFR2: force immediate full frame on `request_keyframe`)
│                   └── 🗄️ [Master DB [Online/Offline]]₂․₄․₁․₁․₁: In-memory `activeHostMonitorIndex` & `relayMonitors` / `relayInputs` Maps
│                        └── 🗄️ [Sub Master/Fact DB]₂․₄․₁․₁․₁․₂: `database.json` (`settings.display`)
│                             └── 🗄️ [Transaction DB]₂․₄․₁․₁․₁․₁․₂: `logs[]` (`MONITOR_SWITCH`, `STREAM_REFRESH`)
│
├── 💼 [BR]₃: Canonical Tier-2 Action Toolbar, Collaboration, Host Control & Capture
│    ├── 🖱️ [EL]₃․₁: Unified `DeskSessionToolbarBuilder` Action Registry (`MINI-06`)
│    │    └── 🖥️ [FE]₃․₁․₁: Build `MiniDeskForm.pnlActionIcons` (`MinTier <= Mini`) and `MainForm.sessionFloatingToolbar` (`MinTier <= Desk`) from `GetCanonicalActions()` (FR1: hide `elevation` (`🔐`) in Mini; FR2: keep compact icon text on `<=44px` buttons; Pass: zero duplicated definitions | Fail: hand-coded drift flagged by `MINI-06`)
│    │         └── ⚙️ [BE]₃․₁․₁․₁: `DeskSessionToolbarBuilder.GetCanonicalActions()` + `TierCapability` enum (`Web=1, Mini=2, Desk=3`)
│    │              └── 🗄️ [Master DB [Online/Offline]]₃․₁․₁․₁․₁: `config/tier-features-registry.json` (`miniStatus`, `webStatus`, `deskStatus`)
│    │                   └── 🗄️ [Sub Master/Fact DB]₃․₁․₁․₁․₁․₂: `requirement/PRODUCT_LAUNCH_3TIER_MATRIX.md`
│    │                        └── 🗄️ [Transaction DB]₃․₁․₁․₁․₁․₁․₂: `requirement/remote_access_master_issue_registry.md`
│    ├── 🖱️ [EL]₃․₂: Explicit Input Lock, Privacy Curtain, Actions & Keyboard Menus (`MINI-02`)
│    │    └── 🖥️ [FE]₃․₂․₁: `btnBlock` (`🚫`), `btnPrivacy` (`⦸`), `btnActions` (`⚡`), `btnKeyboard` (`⌨️`) (FR1: explicit `block_input_on`/`block_input_off` & `privacy_mode_on`/`privacy_mode_off`; FR2: Restart confirmation dialog; Pass: host locks/unlocks deterministically | Fail: `block_input_on/off` dropped flagged by `MINI-02`)
│    │         └── ⚙️ [BE]₃․₂․₁․₁: `MainForm.ExecuteAdminCommand()` (BFR1: add `case "block_input_on":` & `case "block_input_off":` keeping `block_input` toggle adapter; Pass: `BlockInput(true/false)` synced to `chkPermBlockLocal` | Fail: unhandled switch arm)
│    │              └── 🗄️ [Master DB [Online/Offline]]₃․₂․₁․₁․₁: Runtime `isLocalInputBlockedByRemote` / `isPrivacyModeActive`
│    │                   └── 🗄️ [Sub Master/Fact DB]₃․₂․₁․₁․₁․₂: `database.json` (`sessions_active[].permissions`)
│    │                        └── 🗄️ [Transaction DB]₃․₂․₁․₁․₁․₁․₂: `logs[]` (`ADMIN_CMD_AUDIT`)
│    ├── 🖱️ [EL]₃․₃: Bi-Directional Clipboard, In-Session Chat, Favorites & Swap Sides (`MINI-09`, `MINI-11`)
│    │    └── 🖥️ [FE]₃․₃․₁: `btnClip` (`📋`), `btnChat` (`💬`), `btnFavorite` (`★`), `btnSwitchSides` (`⇔`), `btnFiles` (`🗄️`) (FR1: single `SynchronizeClipboardNow(bool silent)` with image+text+echo guard; FR2: `btnFiles` hides `MiniDeskForm` cleanly when opening Full Desk File Transfer; Pass: zero echo loops & zero dual overlapping windows | Fail: duplicate clipboard methods flagged by `MINI-09`)
│    │         └── ⚙️ [BE]₃․₃․₁․₁: `MainForm.SynchronizeClipboardNow()`, `OpenInSessionChat()`, `AddCurrentTargetToFavorites()`, `RequestSwitchSides()` + `POST/GET /api/relay/clipboard` & `/api/chat/:sessionId`
│    │              └── 🗄️ [Master DB [Online/Offline]]₃․₃․₁․₁․₁: `database.json` (`contacts[]`, `chat_messages[]`) + `relayClipboard` Map
│    │                   └── 🗄️ [Sub Master/Fact DB]₃․₃․₁․₁․₁․₂: `database.json` (`groups[]`, `sessions_active[]`)
│    │                        └── 🗄️ [Transaction DB]₃․₃․₁․₁․₁․₁․₂: `logs[]` (`CLIPBOARD`, `CHAT`, `CONTACT_SAVED`, `SWAP_SIDES`)
│    └── 🖱️ [EL]₃․₄: Screenshot, Session Recording (`PRO`) & Whiteboard Annotation (`MINI-03`, `MINI-04`)
│         └── 🖥️ [FE]₃․₄․₁: `btnShot` (`📸`), `btnRecord` (`📹 PRO`/`🔴 REC`), `btnWhiteboard` (`✏️`) (FR1: Screenshot saves PNG + clipboard; FR2: Recording writes real frame sequence + `manifest.json` until stopped; FR3: Whiteboard intercepts mouse strokes & paints normalized `0..1` overlay; Pass: playable/viewable artifacts & visible ink | Fail: empty folder or invisible strokes flagged by `MINI-03`/`MINI-04`)
│              └── ⚙️ [BE]₃․₄․₁․₁: `CaptureRemoteScreenshotPublic()`, `ToggleSessionRecording()` + frame writer hook, `ToggleWhiteboard()` + stroke renderer
│                   └── 🗄️ [Master DB [Online/Offline]]₃․₄․₁․₁․₁: Local `Pictures\jDroid-X-Desk\Screenshots`, `Videos\jDroid-X-Desk\Recordings`, runtime `WhiteboardStrokes`
│                        └── 🗄️ [Sub Master/Fact DB]₃․₄․₁․₁․₁․₂: `database.json` (`settings.recording`)
│                             └── 🗄️ [Transaction DB]₃․₄․₁․₁․₁․₁․₂: `logs[]` (`CAPTURE_EVENT`, `RECORDING_START/STOP`)
│
└── 💼 [BR]₄: Incoming Host Authorization, Tray Lifecycle & Schema Parity
     ├── 🖱️ [EL]₄․₁: Shared Consent Dialog, Auto-Accept & Clean Unsubscribe (`MINI-08`)
     │    └── 🖥️ [FE]₄․₁․₁: `MainForm.HandleIncomingViewerActivity(owner, onAccepted)` → `JDroidXIncomingSessionDialog` (FR1: unsubscribe `OnViewerActivity` on `FormClosed`; FR2: allow consent dialog to restore/appear `TopMost` even when Mini is minimized/hidden to tray; FR3: remove unused `activeMiniIncomingDialog`; Pass: untrusted viewer ALWAYS prompts once | Fail: silent drop when in tray flagged by `MINI-08`)
     │         └── ⚙️ [BE]₄․₁․₁․₁: `EmbeddedRelayServer.AuthorizeViewer()` / `RejectViewer()` / `DisconnectAllViewers()`
     │              └── 🗄️ [Master DB [Online/Offline]]₄․₁․₁․₁․₁: `database.json` (`settings.access.trustedViewerIds`, `autoAcceptTrustedPeers`, `unattendedAccess`)
     │                   └── 🗄️ [Sub Master/Fact DB]₄․₁․₁․₁․₁․₂: `database.json` (`sessions_active[]`)
     │                        └── 🗄️ [Transaction DB]₄․₁․₁․₁․₁․₁․₂: `logs[]` (`INCOMING_CONSENT_AUDIT`)
     └── 🖱️ [EL]₄․₂: C# ↔ Node.js Model Schema & Registry Alignment (`MINI-14`)
          └── 🖥️ [FE]₄․₂․₁: Truthful per-tier status badges (`webStatus`, `miniStatus`, `deskStatus`) + live `recentDeskIds` merge (FR1: split stub/bug/verified honestly; Pass: zero false-green badges | Fail: stale hardcoded `"verified"` flagged by `MINI-14`)
               └── ⚙️ [BE]₄․₂․₁․₁: Align `models/db-context.js` defaults with `Native/1_Models/NativeDataModels.cs` + `GET /api/system/tier-features`
                    └── 🗄️ [Master DB [Online/Offline]]₄․₂․₁․₁․₁: `database.json` (`settings` SSOT) + `config/tier-features-registry.json`
                         └── 🗄️ [Sub Master/Fact DB]₄․₂․₁․₁․₁․₂: `models/database.json` (sync mirror)
                              └── 🗄️ [Transaction DB]₄․₂․₁․₁․₁․₁․₂: `logs[]` (`SETTINGS_SYNC`, `REGISTRY_AUDIT`)
```

### 7.3 Chronological Remediation Waves (`MINI-01` → `MINI-14`)
1. **Wave M0 (P0 Security & Core Handshake):** `MINI-01` (preserve `overridePasscode`), `MINI-02` (`block_input_on/off` host handlers + button sizing/theme), `MINI-05` (`SetActiveHostMonitorIndex(-1/3)` + `case "request_keyframe":`).
2. **Wave M1 (OOPS/MVC Deduplication & Shared SSOT):** `MINI-06` (`DeskSessionToolbarBuilder.GetCanonicalActions()` in both forms), `MINI-12` (add `refresh_keyframe`), `MINI-07` (shared `db` + single `RecordRecentDeskId`), `MINI-09` (single `SynchronizeClipboardNow`), `MINI-10` (single validator + loopback guard), `MINI-11` (hide Mini on File Manager switch).
3. **Wave M2 (Real Implementations for Advertised Tools):** `MINI-03` (frame-sequence recording + `manifest.json`), `MINI-04` (Whiteboard stroke capture & render), `MINI-08` (tray consent wakeup + delegate unsubscribe).
4. **Wave M3 (UI Hygiene, Schema Parity & Registry Truth):** `MINI-13` (8 UI/state/hardcode fixes including Loopback Shield overlay in Mini), `MINI-14` (`models/db-context.js` alignment + `recentDeskIds` merge + truthful `tier-features-registry.json`).




---

## 8. Closed-Loop Master Architecture: Settings SmartFit, Live Feature-Matrix Gating & HITL SOP (2026-12-21)

> **Cross-References:** [settings-studio.txt](file:///c:/Users/jiten/jAnitGravity/jDroid-X-Desk/requirement/settings-studio.txt) (`SET-01..06` Coordinate Tree) · [server-admin.txt](file:///c:/Users/jiten/jAnitGravity/jDroid-X-Desk/requirement/server-admin.txt) (§6 Live Feature-Matrix Gating Coordinate Tree) · [remote_access_master_issue_registry.md](file:///c:/Users/jiten/jAnitGravity/jDroid-X-Desk/requirement/remote_access_master_issue_registry.md) (`WEB-01..16`, `MINI-01..14`, `RCA-R01..13`).

### 8.1 5-Pillar Optimization Hierarchy (`Quality → Flexible Features → High Speed → Performance → Low Cost`)
1. **Best Quality Floor:** Strict zero-error/zero-warning C# compile, `JS_OK`, `CultureInfo.InvariantCulture` JSON manifests, strict IP/URL/loopback anti-mirror validation, dirty-draft protection against orientation/tab-switch data loss, and truthful feature status.
2. **Flexible Variety Features:** Single live `config/tier-features-registry.json` edited in `features.html` (`PUT /api/system/tier-features`) dynamically enables/disables controls across `Web`, `Mini`, and `Desk` without recompiling binaries.
3. **High-Speed Balanced Approach:** mtime-cached JSON registry reads (`DeskSessionToolbarBuilder`), greedy row-break toolbar sizing, and parallel non-conflicting remediation waves.
4. **Performance Maximised:** Disk JPEG recording moved outside `lock(frameLock)` with `recordingLock`, `1000ms` keyframe cooldown + `hostWakeEvent.Set()` (zero unbounded `ThreadPool` pushes), `1.5 MB` clipboard image cap with `using` disposal + SHA-256 echo suppression.
5. **Low Cost Value:** Single universal portable `.exe` + zero-install Web gateway reusing shared OOPS/MVC models, zero duplicate handlers, and zero paid third-party runtime dependencies.

### 8.2 Safe Duplicate / Redundant Code Removal Checklist (Zero Broken Callers)
- Dead dummy Full Desk button `"Virtual 1080p"` (**removed** in `RCA-R07`).
- Duplicate `MiniDeskForm.InvalidateRemoteCanvas()` (**removed** during `RCA-R01..13` compile check).
- Dead `activeMiniIncomingDialog` field & `RemoteCanvas_MouseClick` (**removed** in `MINI-08`/`MINI-13`).
- Redundant hand-coded toolbar arrays in `MiniDeskForm` and `MainForm.BuildFloatingSessionToolbar()` (**replaced** by `DeskSessionToolbarBuilder.BuildToolbarButtonsForTier()`).
- Hardcoded `'2.5.5.22'` fallback in `app.js` (**removed** in `RCA-R11`).
- Pending cleanup (after caller grep = 0): extra `new DatabaseContext()` instantiations in `MainForm.cs:103,871,1036` and save-only `General` switches (`openAddressBookOnStartup`, `autoUpdate` — wire before next release).

### 8.3 Scenario-Based HITL Standard Operating Procedure (`Start → End → Start` Closed-Loop)
1. **Stage 0 — Pre-Flight & Process Safety:** Verify `Get-Process jDroid-X-Desk` (close before `compile_native.bat`); confirm `node --check` & `JSON.parse` pass.
2. **Stage 1 — Feature-Matrix Gate Verification:** Open `/features.html` → untick one `Web` item (e.g., Whiteboard) and one `Mini` item → verify `PUT /api/system/tier-features` returns HTTP 200 → reload Web / reopen Mini and confirm hidden → re-tick to restore.
3. **Stage 2 — Settings SmartFit & Rotation Safety:** Resize Web Settings across `360px` (Mobile Portrait), `844×390` (Mobile Landscape), `768px` (Tablet), `1366px` (Laptop), and `2560px` (4K/TV); edit an input, rotate orientation, switch tabs, and verify zero clipping & zero lost edits.
4. **Stage 3 — Connect → Active → Collaborate → Disconnect → Clean Start:** Connect Mini→Desk with blank passcode (saved password preserved) and explicit passcode; test `block_input_on/off`, `Monitor Switch` (1/All), `🔄` Refresh (1s cooldown), Clipboard text/image (`<=1.5 MB`), Whiteboard (SmartFit resize parity), Recording (`frame_*.jpg` + valid `manifest.json`), and Disconnect (recording stopped, manifest flushed, whiteboard cleared, `lblMyDeskStatus` reset to `Ready`).
5. **Stage 4 — Live Signed Build & Sync:** Run `compile_native.bat` after closing running instance, verify Authenticode signature + `version.json`, and run `node test.js` only when explicitly confirmed.


---

## 9. Full Desk (Tier 3 Master & Admin) Complete Screen-by-Screen Coordinate Tree (`ROOT ⊃ BR ⊃ EL ⊃ FE ⊃ BE ⊃ DB`, 2026-12-21)

> **Scope:** Every screen, header, bar, tab, button, icon, textbox, listbox/DataGridView, description, and live Feature-Matrix gate inside **jDroid-X Desk (Full & Admin) `v2.5.5.31`** (`MainForm*.cs`, `DeskSessionToolbarBuilder.cs`, `InstallationManager.cs`, `routes/system-health-routes.js`, `config/tier-features-registry.json`, `database.json`).
> **Master Rule (`jDroid-X-Desk_rules` #8):** `Web (Lite) ⊂ Mini (Standard) ⊂ Desk (Full & Admin)`. `Settings & Relay Studio` is locked `ON` in Full Desk (anti-lockout invariant).

```text
ROOT: jDroid-X Desk (FULL & ADMIN v2.5.5.31) APPLICATION MASTER PLAN
│
├── 💼 [BR]₁: Global Shell, Top Header Bar, Activity Bar, Tab Bar & Status Footer
│    ├── 🖱️ [EL]₁․₁: Top Header Bar (`topHeaderBar` — Brand, Engine Switcher, Telemetry Strip, Layout & Theme Controls)
│    │    ├── 🖥️ [FE]₁․₁․₁: Brand (`jDroid-X` + live `v2.5.5.31`), `panelMetaEngine` dropdown, `System RAM`/`GPU RAM`/`Disk`/`Colab Relay`/`Heartbeat` telemetry boxes, layout toggles (`Activity Bar`, `Left Drawer`, `Right Inspector`, `Bottom Dock`), `cbHeaderThemeSelector` (FR1: clamp `centerColabTelemetry.Width = Math.Min(770, avail)` between `leftBrand.Right` & `rightLayoutControls.Left` with `BringToFront()`; FR2: single Resize handler only; Pass: zero clipping at `1000px–3840px`; Fail: clipped theme dropdown)
│    │    │    └── ⚙️ [BE]₁․₁․₁․₁: `MainForm.BuildTopHeaderContent()` + `ThemePalette.SetTheme()` + `StartColabTelemetryMonitor()` (BFR1: persist theme to `database.json`; BFR2: never overwrite `customDomain` with loopback)
│    │    │         └── 🗄️ [Master DB [Online/Offline]]₁․₁․₁․₁․₁: `database.json` (`settings.theme`, `settings.connection`)
│    │    │              └── 🗄️ [Sub Master/Fact DB]₁․₁․₁․₁․₁․₂: `models/database.json` (Web mirror)
│    │    │                   └── 🗄️ [Transaction DB]₁․₁․₁․₁․₁․₁․₂: `logs[]` (`THEME_CHANGE`, `ENGINE_SWITCH`)
│    ├── 🖱️ [EL]₁․₂: Left Activity Bar (`activityBar`) & Center Tab Bar (`mainTabBar`)
│    │    ├── 🖥️ [FE]₁․₂․₁: Icon buttons & tabs: `Console` (`🖥️`), `FileTransfer` (`📁`), `Terminal` (`💻`), `Fleet` (`🗄️`), `History` (`📜`), `ServerAdmin` (`🛡️`), `MindMap` (`🕸️`), `Settings` (`⚙️`) + bottom Gear (FR1: `UseMnemonic = false` so `&` never disappears; FR2: gated live via `DeskSessionToolbarBuilder.IsFeatureEnabledForTier()`; FR3: `Settings` always ON [anti-lockout]; Pass: unticked tab hidden immediately on Save; Fail: stale/missing `&` or lockout)
│    │    │    └── ⚙️ [BE]₁․₂․₁․₁: `MainForm.Layout.cs` (`BuildActivityBarContent()`, `BuildMainTabBar()`, `SwitchWorkspaceView()`) + `DeskSessionToolbarBuilder.IsFeatureEnabledForTier()` (BFR1: `openAddressBookOnStartup` executes ONLY after `BuildCenterEditorContent()` & dock ordering)
│    │    │         └── 🗄️ [Master DB [Online/Offline]]₁․₂․₁․₁․₁: `%LocalAppData%\jDroid-X-Desk\config\tier-features-registry.json` (or workspace `config/` in dev)
│    │    │              └── 🗄️ [Sub Master/Fact DB]₁․₂․₁․₁․₁․₂: Static `_registryCache` (mtime-cached)
│    │    │                   └── 🗄️ [Transaction DB]₁․₂․₁․₁․₁․₁․₂: `logs[]` (`FEATURE_GATE_SYNC`)
│    └── 🖱️ [EL]₁․₃: Right Inspector (`collapsibleRightInspector`), Bottom Dock (`collapsibleBottomDock`) & Footer Marquee (`footerStatusBar`)
│         └── 🖥️ [FE]₁․₃․₁: 6-row Telemetry HUD + `📸 Capture Session Frame` button; 3 dock tabs (`PowerShell Terminal` + `Execute`, `Relay & Traffic Output` listbox, `System Diagnostics` CPU/RAM/OS labels) (FR1: dock visibility gated by `Bottom Dock` matrix row; Pass: clean command output & live logs; Fail: UI freeze on long output)
│              └── ⚙️ [BE]₁․₃․₁․₁: `MainForm.Layout.cs` (`BuildRightInspectorContent()`, `BuildBottomDockContent()`) + `CaptureRemoteScreenshotPublic()`
│                   └── 🗄️ [Master DB [Online/Offline]]₁․₃․₁․₁․₁: Runtime telemetry & `lbTrafficLogs`
│                        └── 🗄️ [Sub Master/Fact DB]₁․₃․₁․₁․₁․₂: `database.json` (`sessions_history[].stats`)
│                             └── 🗄️ [Transaction DB]₁․₃․₁․₁․₁․₁․₂: `logs[]` (capped)
│
├── 💼 [BR]₂: Remote Desktop Console (`Console` Tab — Hub, Consent & Active Viewport)
│    ├── 🖱️ [EL]₂․₁: Identity Card, Remote Connector, LAN Scan & Recent Workstations
│    │    ├── 🖥️ [FE]₂․₁․₁: `THIS DESK` 9-digit ID + `Copy` + `Invite` + `⬇ .EXE`; `REMOTE DESK` textbox + `▾` recent LRU dropdown + `Connect` / `Disconnect` buttons; `Scan LAN` button; Quick Pills (`Run Script`, `Engines`, `Guide`); `GDI+ Blit` / `LAN Fallback` switches (FR1: validate ALL inputs including `directTarget` card clicks via `ValidateAndNormalizeTargetDeskId()`; FR2: block self-ID, loopback `localhost`/`127.0.0.1`/`[::1]`/`0.0.0.0`, and local IPv4s; FR3: preserve saved workstation passcode when Mini/Full passcode box is blank; Pass: connects with `X-Passcode`; Fail: blocked before network call with warning toast)
│    │    │    └── ⚙️ [BE]₂․₁․₁․₁: `MainForm.InitiateRemoteConnection()` → `ToggleSessionConnection(directTarget, overridePasscode)` + `DeskSessionToolbarBuilder.ValidateAndNormalizeTargetDeskId()` + `LanDiscoveryEngine` (UDP `8089`)
│    │    │         └── 🗄️ [Master DB [Online/Offline]]₂․₁․₁․₁․₁: `database.json` (`settings.general.lastConnectedDeskId`, `recentDeskIds[]`, `devices[]`)
│    │    │              └── 🗄️ [Sub Master/Fact DB]₂․₁․₁․₁․₁․₂: `database.json` (`sessions_active[]`)
│    │    │                   └── 🗄️ [Transaction DB]₂․₁․₁․₁․₁․₁․₂: `logs[]` (`SESSION_CONNECT_ATTEMPT`, `RECENT_DESK_RECORDED`)
│    ├── 🖱️ [EL]₂․₂: Inline Host 5-Permission Consent Bar & Tray Dialog
│    │    └── 🖥️ [FE]₂․₂․₁: `Input`, `Clipboard`, `Files`, `Lock Host`, `Host Priority` checkboxes + `Accept` / `Disconnect` buttons + `JDroidXIncomingSessionDialog` (FR1: untrusted viewers ALWAYS prompt `TopMost` even from tray; FR2: `Reject` re-hides Mini if previously hidden; Pass: permissions enforced on host; Fail: silent drop or stuck visible window)
│    │         └── ⚙️ [BE]₂․₂․₁․₁: `MainForm.HandleIncomingViewerActivity(owner, onAccepted, onRejected)` + `EmbeddedRelayServer.AuthorizeViewer()` / `RejectViewer()`
│    │              └── 🗄️ [Master DB [Online/Offline]]₂․₂․₁․₁․₁: `database.json` (`settings.access.trustedViewerIds`, `autoAcceptTrustedPeers`, `unattendedAccess`)
│    │                   └── 🗄️ [Sub Master/Fact DB]₂․₂․₁․₁․₁․₂: `database.json` (`sessions_active[].permissions`)
│    │                        └── 🗄️ [Transaction DB]₂․₂․₁․₁․₁․₁․₂: `logs[]` (`INCOMING_CONSENT_AUDIT`)
│    └── 🖱️ [EL]₂․₃: Active Viewport Canvas & Canonical Session Floating Toolbar (19 Actions)
│         └── 🖥️ [FE]₂․₃․₁: `viewportCanvas` (`SmartFit` / `Original 1:1` / `Stretch`, `F11` Immersive, Loopback Shield overlay, Whiteboard ink overlay) + toolbar buttons generated from `DeskSessionToolbarBuilder.BuildToolbarButtonsForTier(TierCapability.Desk)` (`Stats`, `Fav`, `Refresh`, `Display`, `Scale`, `Clip`, `Chat`, `Draw`, `Privacy`, `Files`, `Swap`, `Snap`, `Lock Input`, `Shield`, `Actions`, `Keys`, `REC`, `More`, `UAC Elevate`) + `Close` (FR1: active highlights preserved via `UpdateCanonicalButtonStates()` after rebuild; FR2: `GetDisplayedFrameRect()` shared by Paint, `MapCanvasToRemote`, and Whiteboard; FR3: disconnect runs `StopRecordingIfActive()` + `ClearWhiteboardState()` + `SetActiveHostMonitorIndex(0)`; Pass: exact pixel parity & clean reset; Fail: stale ink or orphaned recording)
│              └── ⚙️ [BE]₂․₃․₁․₁: `MainForm.CaptureAndStreaming.cs` + `MainForm.InputAndHost.cs` (`ApplyHostLocalInputBlock`, `TriggerHostKeyframeWake` 1s cooldown, `RecordFrameIfActive` outside `lock(frameLock)`, `SynchronizeClipboardNow` with `using Image` + 1.5 MB cap + SHA-256 hash guard) + `EmbeddedRelayServer` (`/api/relay/keyframe`)
│                   └── 🗄️ [Master DB [Online/Offline]]₂․₃․₁․₁․₁: `Videos\jDroid-X-Desk\Recordings\Session_*\frame_*.jpg` + `manifest.json` (`InvariantCulture`)
│                        └── 🗄️ [Sub Master/Fact DB]₂․₃․₁․₁․₁․₂: `database.json` (`sessions_history[]`, `contacts[]`)
│                             └── 🗄️ [Transaction DB]₂․₃․₁․₁․₁․₁․₂: `logs[]` (`ADMIN_CMD_AUDIT`, `RECORDING_START/STOP`, `CLIPBOARD`)
│
├── 💼 [BR]₃: File Transfer (`FileTransfer` Tab — Dual-Pane Explorer)
│    └── 🖱️ [EL]₃․₁: Local & Remote File Panes + Transfer Controls
│         └── 🖥️ [FE]₃․₁․₁: Local path label + `⬆️ Up` + `Refresh` + file list; center `➡️ Upload` / `⬅️ Down` buttons; Remote path label + file list (FR1: opening from Mini hides `ActiveMiniForm` cleanly; FR2: gated by `File Transfer` matrix row; Pass: zero dual overlapping windows; Fail: blocked path or dual window)
│              └── ⚙️ [BE]₃․₁․₁․₁: `MainForm.OpenRemoteFileManager()` + `MainForm.Subviews.cs` explorer handlers
│                   └── 🗄️ [Master DB [Online/Offline]]₃․₁․₁․₁․₁: `transfers/` + `database.json` (`file_transfers[]`)
│                        └── 🗄️ [Sub Master/Fact DB]₃․₁․₁․₁․₁․₂: `database.json` (`sessions_active[]`)
│                             └── 🗄️ [Transaction DB]₃․₁․₁․₁․₁․₁․₂: `logs[]` (`FILE_TRANSFER`)
│
├── 💼 [BR]₄: Fleet Workstations (`Fleet` Tab) & Connection History (`History` Tab)
│    ├── 🖱️ [EL]₄․₁: Registered Workstation Fleet (`dgvFleet`)
│    │    └── 🖥️ [FE]₄․₁․₁: DataGridView + `⚡ Connect` + `🗑 Delete` buttons (FR1: self-workstation delete blocked; FR2: delete prompts Archive vs Purge vs Cancel; Pass: grid refreshes & tombstones stored; Fail: deletes active self ID)
│    │         └── ⚙️ [BE]₄․₁․₁․₁: `MainForm.DeleteSavedWorkstation()` + `DatabaseContext.DeleteWorkstationRecord()`
│    │              └── 🗄️ [Master DB [Online/Offline]]₄․₁․₁․₁․₁: `database.json` (`devices[]`, `contacts[]`, `deletedWorkstations[]`)
│    │                   └── 🗄️ [Sub Master/Fact DB]₄․₁․₁․₁․₁․₂: `database.json` (`groups[]`)
│    │                        └── 🗄️ [Transaction DB]₄․₁․₁․₁․₁․₁․₂: `logs[]` (`WORKSTATION_DELETE`)
│    └── 🖱️ [EL]₄․₂: Auditable Session Logs (`dgvHistory`)
│         └── 🖥️ [FE]₄․₂․₁: DataGridView + `🗑️ Clear Logs` button (FR1: gated by `Connection History & Audit Logs` matrix row; Pass: accurate timestamps, duration, notes; Fail: stale records after clear)
│              └── ⚙️ [BE]₄․₂․₁․₁: `DatabaseContext.Sessions` + `MainForm.Subviews.cs`
│                   └── 🗄️ [Master DB [Online/Offline]]₄․₂․₁․₁․₁: `database.json` (`sessions[]`, `sessions_history[]`)
│                        └── 🗄️ [Sub Master/Fact DB]₄․₂․₁․₁․₁․₂: `database.json` (`sessions_active[]`)
│                             └── 🗄️ [Transaction DB]₄․₂․₁․₁․₁․₁․₂: `logs[]` (`SESSION_END`)
│
├── 💼 [BR]₅: Settings & Security Studio (`Settings` Tab — Master Control Center)
│    ├── 🖱️ [EL]₅․₁: Responsive `SplitContainer` & Tree Navigation (`settingsTree`)
│    │    └── 🖥️ [FE]₅․₁․₁: Nodes: **`🎛️ Feature Matrix (Web ⊂ Mini ⊂ Desk)`**, `General`, `Connection`, `Security`, `Display`, `Account`, `Readme`, `Help`, `About`, `License`, `Copyright` + Header **`💾 Save & Apply`** (FR1: `FixedPanel = Panel1`, `Panel1MinSize = 180`, `Panel2MinSize = 360`, clamped `190–230px` on Resize & VisibleChanged; collapses `<640px`; FR2: `UseMnemonic = false`; FR3: `settingsFormDirty` Save/Discard/Cancel prompt on category switch; Pass: zero giant blank gap & zero lost edits; Fail: silent discard)
│    │         └── ⚙️ [BE]₅․₁․₁․₁: `MainForm.Subviews.cs` (`InitializeSettingsStudioView()`, `SaveSettingsAndPendingMatrix()`)
│    │              └── 🗄️ [Master DB [Online/Offline]]₅․₁․₁․₁․₁: `%LocalAppData%\jDroid-X-Desk\database.json`
│    │                   └── 🗄️ [Sub Master/Fact DB]₅․₁․₁․₁․₁․₂: `models/database.json`
│    │                        └── 🗄️ [Transaction DB]₅․₁․₁․₁․₁․₁․₂: `logs[]` (`SETTINGS_SAVED`)
│    ├── 🖱️ [EL]₅․₂: Live 3-Tier Feature Matrix Panel (`RenderFeatureMatrixPanel()`)
│    │    └── 🖥️ [FE]₅․₂․₁: `DataGridView` (`Group`, `Feature`, `Web (Lite)`, `Mini (Std)`, `Full Desk` checkboxes) + live summary (`Web: X/30 | Mini: Y/30 | Desk: Z/30`) + **`🌐 Web Matrix`** button + **`💾 Save Matrix`** button (FR1: strict subset cascade `Web ⇒ Mini ⇒ Desk`, `!Desk ⇒ !Mini && !Web`, `!Mini ⇒ !Web`; FR2: `Settings & Relay Studio` locked `ON` for Full Desk [anti-lockout]; FR3: header `Save & Apply` also saves `pendingMatrixEntries`; Pass: live rebuild of Full Desk toolbar, tabs, activity bar & open Mini toolbar; Fail: corrupted JSON or lockout)
│    │         └── ⚙️ [BE]₅․₂․₁․₁: `DeskSessionToolbarBuilder.LoadTierFeatureEntries()` / `ApplyTierCascade()` / `SaveTierFeatureEntries()` (atomic `.tmp → Replace`) + `routes/system-health-routes.js` (`GET/PUT /api/system/tier-features`, atomic `.tmp → renameSync`) + Web `visibilitychange` refresh
│    │              └── 🗄️ [Master DB [Online/Offline]]₅․₂․₁․₁․₁: Embedded & provisioned `config/tier-features-registry.json` (`InstallationManager.GetUserDataDirectory()`)
│    │                   └── 🗄️ [Sub Master/Fact DB]₅․₂․₁․₁․₁․₂: Static `_registryCache` + Web `this._tierFeatureFlags`
│    │                        └── 🗄️ [Transaction DB]₅․₂․₁․₁․₁․₁․₂: `requirement/remote_access_master_issue_registry.md`
│    └── 🖱️ [EL]₅․₃: General, Connection, Security, Display, Account & Info Sub-Panels
│         └── 🖥️ [FE]₅․₃․₁: Dynamic-width `ModernSwitch`, `TextBox`, `addCard`, `addBtn` (`Anchor = Left | Right`) (FR1: `autoUpdate` gates silent `CheckForUpdates(true)`; `openAddressBookOnStartup` opens Fleet post-layout when enabled; `hideLocalTaskbar` & `requestComment` wired in session lifecycle; Pass: zero fixed-width clipping; Fail: save-only no-op toggle)
│              └── ⚙️ [BE]₅․₃․₁․₁: `DatabaseContext.Save()` + `AutoUpdateManager`
│                   └── 🗄️ [Master DB [Online/Offline]]₅․₃․₁․₁․₁: `database.json` (`settings.*`)
│                        └── 🗄️ [Sub Master/Fact DB]₅․₃․₁․₁․₁․₂: `models/db-context.js` (schema mirror)
│                             └── 🗄️ [Transaction DB]₅․₃․₁․₁․₁․₁․₂: `logs[]` (`SETTINGS_SAVED`)
│
└── 💼 [BR]₆: Server Admin & Open-Source Engines (`ServerAdmin` Tab)
     └── 🖱️ [EL]₆․₁: Engine Switcher, Colab/Cloudflare Controls & Web Backup
          └── 🖥️ [FE]₆․₁․₁: Engine cards (`jDroid-X Relay`, `RustDesk`, `Sunshine :47990`, `Guacamole`), `🌐 Open Web Backup`, `🔄 Sync database.json`, `💾 Save & Apply`, log export/purge (FR1: gated by `Server Admin` matrix row; Pass: HTTP 200 sync with `admin.html` & `features.html`; Fail: split-brain config)
               └── ⚙️ [BE]₆․₁․₁․₁: `SaveServerConfigFromUi()`, `ExportAdminLogs()`, `/api/admin/config`, `/api/admin/engine/switch`
                    └── 🗄️ [Master DB [Online/Offline]]₆․₁․₁․₁․₁: `database.json` (`engines[]`, `serverConfig`)
                         └── 🗄️ [Sub Master/Fact DB]₆․₁․₁․₁․₁․₂: `colab_tunnel.txt`
                              └── 🗄️ [Transaction DB]₆․₁․₁․₁․₁․₁․₂: `logs[]` (`ENGINE_SWITCH`, `HTTP_TRAFFIC`)
```
