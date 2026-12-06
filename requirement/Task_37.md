# Task 37: Dual-Scenario Ingress Self-Healing, Cloudflare Error 1033 Remediation & Coordinate Tree Governance

> **Date:** 2026-11-21  
> **Status:** 🟢 COMPLETED & VERIFIED (256/256 Automated Assertions Passing)  
> **Governance:** Closed Circuit (JEET / jDroid-X) | Prime Directives 1-6

---

## 1. Executive Summary & Problem Context
When distributing `jDroid-X-Desk.exe` across independent machines, two distinct execution scenarios must be seamlessly arbitrated:
1. **Scenario 1 (Remote Client Machine / Standalone Mode)**:
   - The user downloads `jDroid-X-Desk.exe` from `https://desk.jdroid-x.com/download` onto a fresh machine that lacks local backend service files (`server.js`, `cloudflared.exe`, tunnel configs).
   - If `desk.jdroid-x.com` is offline (or throwing Cloudflare Error 1033), the splash screen must recognize that host service files are not present, inform the operator cleanly (`Client Mode: Relevant service files not found`), and poll until the central host gateway becomes active.
2. **Scenario 2 (Primary Laptop / Central Host Node)**:
   - When `jDroid-X-Desk.exe` is run on this laptop, it detects that local host service files are present.
   - If `desk.jdroid-x.com` is down, it displays `Primary Host Detected: Starting required background services...`, launches Node.js Gateway (Port 7700) and Cloudflare Tunnel silently (`CREATE_NO_WINDOW`, 0 command windows), checks for duplicate instances, and brings `desk.jdroid-x.com` online (resolving Error 1033).
   - Once online, both this host laptop and the Scenario 1 remote client automatically unblock and display the 2-step Desk Connection screen.

---

## 2. Root Cause Analysis (RCA) & Reverse Engineering Analysis (REA)

### A. Root Cause Analysis (RCA)
1. **RCA-1 (Localhost Only Probe)**: `SplashScreenForm.cs` was only probing `127.0.0.1:7700` and never queried the genuine public ingress endpoint (`https://desk.jdroid-x.com/api/health`).
2. **RCA-2 (Missing Node Role Segregation)**: `SplashScreenForm` executed `cmd.exe /c scripts\jdroid-x-desk-tunnel.bat` unconditionally. On remote client desks (where `scripts/` does not exist), this caused unhandled failures or silent hangs.
3. **RCA-3 (Cascading CMD Windows & Duplicate Processes)**: Running `.bat` files spawned visible command prompt windows that crashed on unescaped ampersands (`&`) and parenthetical syntax errors.
4. **RCA-4 (Cloudflare Error 1033 Origin Isolation)**: Cloudflare returns Error 1033 whenever the edge network receives a request for `desk.jdroid-x.com`, but the local daemon (`cloudflared`) or origin server (`127.0.0.1:7700`) is offline.

### B. Reverse Engineering Analysis (REA - Ground Truth from AnyDesk)
1. **Role Identification**: AnyDesk differentiates between standalone portable client instances and installed service hosts (`main - Install status: not installed (<4)`).
2. **Tri-Process Sharding**: AnyDesk spawns background daemons (`--local-service`, `--local-control`) using native Win32 `CreateProcessW` with `CREATE_NO_WINDOW (0x08000000)`, never using batch files or opening console windows.
3. **Graceful Poll / Recovery**: When the signaling network is unreachable, AnyDesk's UI does not freeze; it displays a yellow warning dot and retries in background fibers (`anynet.punch_connector`).

---

## 3. Coordinate Tree (`ROOT ⊃ BR ⊃ EL ⊃ FE ⊃ BE ⊃ DB`) Structured Plan

```
ROOT: APPLICATION MASTER PLAN
│
├── 💼 [BR]₁: Operator Authentication & Identity
│    ├── 🖱️ [EL]₁․₁: Email Entry Affordance
│    │    ├── 🖥️ [FE]₁․₁․₁: Input Field & Floating Label (FR1: Normalize lowercase; FR2: Regex validation; Test: PASS on valid email, FAIL on malformed)
│    │    │    ├── ⚙️ [BE]₁․₁․₁․₁: Email Normalization & Sanitizer API (BFR1: Trim whitespace; BFR2: Reject disposable domains)
│    │    │    │    ├── 🗄️ [DB]₁․₁․₁․₁․₁: `users.normalized_email` Column & Unique Index
│    │    │    │    ├── 🗄️ [Master DB [Online/Offline]]₁․₁․₁․₁․₁: `users.normalized_email` Record
│    │    │    │    │    └── 🗄️ [Sub Master/Fact DB]₁․₁․₁․₁․₁․₂: `change_log.email_query` Record
│    │    │    │    │    │    └── 🗄️ [TransactionDB]₁․₁․₁․₁․₁․₁․₂: `audit_log.email_query` Record
│    │    │    └── ⚙️ [BE]₁․₁․₁․₂: Disposable Domain Blocklist Filter
│    │    │         └── 🗄️ [DB]₁․₁․₁․₂․₁: `security.disposable_domains` Set
│    │    └── 🖥️ [FE]₁․₁․₂: Real-Time Error Micro-Badge
│    │         └── ⚙️ [BE]₁․₁․₂․₁: Inline Syntax Validation Endpoint
│    └── 🖱️ [EL]₁․₂: Password Entry Affordance
│         └── 🖥️ [FE]₁․₂․₁: Password Field & Visibility Toggle (FR3: Enforce min 8 chars; FR4: Mask input)
│              └── ⚙️ [BE]₁․₂․₁․₁: Argon2id Hash Verifier (BFR3: Salted hash match; BFR4: Rate limit 5 attempts)
│                   ├── 🗄️ [Master DB [Online/Offline]]₁․₂․₁․₁․₁: `users.password_hash` Column
│                   │    └── 🗄️ [Sub Master/Fact DB]₁․₂․₁․₁․₂: `security_log.auth_attempts` Record
│                   │    │    └── 🗄️ [TransactionDB]₁․₂․₁․₁․₃: `audit_log.login_events` Record
│
├── 💼 [BR]₂: Remote Console & Desk Connection
│    ├── 🖱️ [EL]₂․₁: 9-Digit Desk Identifier Affordance
│    │    ├── 🖥️ [FE]₂․₁․₁: Formatted Masked Input `___-___-___` (FR5: Numeric digits only; FR6: Anti-Mirror self-connect block)
│    │    │    ├── ⚙️ [BE]₂․₁․₁․₁: `GET /api/signaling/lookup/:deskId` (BFR5: Normalize digits; BFR6: Query live directory)
│    │    │    │    ├── 🗄️ [DB]₂․₁․₁․₁․₁: `devices.desk_id` Column & Index
│    │    │    │    ├── 🗄️ [Master DB [Online]]₂․₁․₁․₁․₁: `signaling_directory.active_nodes`
│    │    │    │    │    └── 🗄️ [Sub Master/Fact DB]₂․₁․₁․₁․₁․₂: `session_history.initiator_desk`
│    │    │    │    │    │    └── 🗄️ [TransactionDB]₂․₁․₁․₁․₁․₁․₂: `connection_logs.session_trace`
│    └── 🖱️ [EL]₂․₂: Host 5-Permission Consent Modal
│         └── 🖥️ [FE]₂․₂․₁: Granular Permission Checkboxes (FR7: Mouse/Key, FR8: Clipboard, FR9: Audio, FR10: Files, FR11: Host Supremacy)
│              └── ⚙️ [BE]₂․₂․₁․₁: `POST /api/signaling/consent` (BFR7: Enforce host lease; BFR8: Issue scoped session JWT)
│                   └── 🗄️ [DB]₂․₂․₁․₁․₁: `sessions.permissions` JSON Column
│
├── 💼 [BR]₃: Ingress Health & Dual-Scenario Preflight
│    ├── 🖱️ [EL]₃․₁: Dual-Scenario Splash Screen Preflight Affordance
│    │    ├── 🖥️ [FE]₃․₁․₁: Reactive Status Cards (`lblStatusTunnel`, `lblStatusGateway`, `lblFooterStatus`)
│    │    │    ├── FR12: Probe `https://desk.jdroid-x.com/api/health` with 1500ms bounded timeout.
│    │    │    ├── FR13 (Scenario 1 - Client Mode): If ingress is down and local service files (`server.js`) are absent:
│    │    │    │    Show `⚠️ desk.jdroid-x.com offline (Error 1033) | ℹ️ Client Mode: Relevant service files not found`.
│    │    │    │    Poll every 2 seconds until host brings gateway online.
│    │    │    ├── FR14 (Scenario 2 - Host Mode): If ingress is down and local service files (`server.js`, `cloudflared.exe`) are present:
│    │    │    │    Show `🟡 Ingress Offline - Primary Host Detected`.
│    │    │    │    Silently autostart Node Gateway (Port 7700) and Cloudflare Tunnel (`CREATE_NO_WINDOW`).
│    │    │    │    Wait up to 8s for HTTP 200 verification (resolving Error 1033).
│    │    │    └── FR15: Zero Command Windows (Prevent `cmd.exe` allocation; reuse existing processes if already running).
│    │    ├── ⚙️ [BE]₃․₁․₁․₁: `GET /api/health` & `GET /ping` Health Probes
│    │    │    ├── BFR9: Return HTTP 200 with dynamic system telemetry and gateway uptime.
│    │    │    └── BFR10: Detect Cloudflare header `cf-connecting-ip` to register external ingress IP.
│    │    └── 🗄️ [DB]₃․₁․₁․₁․₁: `settings.connection.customDomain` & `tunnelPort` in `database.json`
│    │         └── 🗄️ [Master DB [Disk/JSON]]₃․₁․₁․₁․₁: Persistent Configuration Store
│    │              └── 🗄️ [TransactionDB]₃․₁․₁․₁․₁․₁․₂: `logs.ingress_audit` Records
│
├── 💼 [BR]₄: Multi-Desk Cloud Rendezvous & P2P Stream Pipeline
│    ├── 🖱️ [EL]₄․₁: Live Presence Heartbeat Affordance
│    │    ├── 🖥️ [FE]₄․₁․₁: Edge Ingress Status Pill (FR16: Green dot when connected, Yellow dot during reconnect)
│    │    └── ⚙️ [BE]₄․₁․₁․₁: `POST /api/signaling/heartbeat` (BFR11: Ingest 15s heartbeats; BFR12: Sweep stale nodes after 45s)
│    │         └── 🗄️ [DB]₄․₁․₁․₁․₁: `signaling_directory` In-Memory / SQLite Lease Table
│    └── 🖱️ [EL]₄․₂: Dual-Path Video & Input Transport
│         ├── 🖥️ [FE]₄․₂․₁: Direct3D 11 / WebGL 60 FPS Viewport Canvas (FR17: Render 32x32 differential tiles)
│         └── ⚙️ [BE]₄․₂․₁․₁: DXGI Desktop Duplication & STUN NAT Hole-Punching (BFR13: WebRTC DataChannels + Fallback Relay)
│              └── 🗄️ [DB]₄․₂․₁․₁․₁: `connection.stunServers` Cluster in `database.json`
│
├── 💼 [BR]₅: System Monitor & 2-System Traceability Audit
│    ├── 🖱️ [EL]₅․₁: Live Log Streamer & Telemetry HUD
│    │    ├── 🖥️ [FE]₅․₁․₁: Terminal Table & Level Filter Dropdown (FR18: Filter ALL, INFO, WARN, ERROR, SECURITY_AUDIT)
│    │    ├── 🖥️ [FE]₅․₁․₂: Lifecycle Active-View Guard (FR19: Pause stream interval on view leave to save CPU/RAM)
│    │    └── ⚙️ [BE]₅․₁․₁․₁: `GET /api/logs` & `POST /api/logs` Traceability Engine
│    │         └── 🗄️ [DB]₅․₁․₁․₁․₁: `logs` Array in `database.json` (Automated 7-day retention purge)
│    └── 🖱️ [EL]₅․₂: 1-Click JSON Audit Export Affordance
│         ├── 🖥️ [FE]₅․₂․₁: Export Button & Signed JSON File Blob Downloader
│         └── ⚙️ [BE]₅․₂․₁․₁: Serialized Memory Dump Verifier
│
├── 💼 [BR]₆: Device Fleet & Address Book
│    ├── 🖱️ [EL]₆․₁: Batch-Loaded Device Cards Affordance
│    │    ├── 🖥️ [FE]₆․₁․₁: Paginated Card View (FR20: Batch load 8 items; FR21: "Load More Devices" button)
│    │    ├── 🖥️ [FE]₆․₁․₂: Details-on-Demand Toggle (FR22: Expandable drawer for MAC, IP, Access, and Cipher)
│    │    └── ⚙️ [BE]₆․₁․₁․₁: `GET /api/devices?limit=8&page=1` (BFR14: In-memory slicing; BFR15: Relational group join)
│    │         └── 🗄️ [DB]₆․₁․₁․₁․₁: `devices` & `groups` in `database.json`
│    └── 🖱️ [EL]₆․₂: Wake-on-LAN Magic Packet Dispatcher
│         ├── 🖥️ [FE]₆․₂․₁: Wake Button with MAC Validator Regex `^([0-9A-F]{2}[:-]){5}([0-9A-F]{2})$`
│         └── ⚙️ [BE]₆․₂․₁․₁: `POST /api/relay/wake` Bound UDP Broadcast Socket (Port 9 / Subnet Directed)
│
├── 💼 [BR]₇: Live Connection & Mesh Map
│    ├── 🖱️ [EL]₇․₁: Interactive Peer Mesh Graph Affordance
│    │    ├── 🖥️ [FE]₇․₁․₁: SVG / HTML5 Canvas P2P Node Network (FR23: Real-time RTT ping lines; FR24: Canvas memory cleanup on leave)
│    │    └── ⚙️ [BE]₇․₁․₁․₁: `GET /api/system-telemetry` & Node Latency Matrix
│    │         └── 🗄️ [DB]₇․₁․₁․₁․₁: `interfaces` & Network Subnet Bounds
│
├── 💼 [BR]₈: Session & Audit History
│    ├── 🖱️ [EL]₈․₁: Historical Session Ledger Affordance
│    │    ├── 🖥️ [FE]₈․₁․₁: Batch Table (FR25: 10 items per batch; FR26: "Load More Historical Sessions")
│    │    ├── 🖥️ [FE]₈․₁․₂: Debounced Real-Time Search Filter (Target ID, IP, Status)
│    │    └── ⚙️ [BE]₈․₁․₁․₁: `GET /api/sessions?limit=10&page=1&search=...`
│    │         └── 🗄️ [DB]₈․₁․₁․₁․₁: `sessions` Array & Completed Logs
│
├── 💼 [BR]₉: Remote Contacts & Workstation Groups
│    ├── 🖱️ [EL]₉․₁: MeetMyFriend Partner Directory Affordance
│    │    ├── 🖥️ [FE]₉․₁․₁: Partner Card Grid & Group Filter Pill Bar
│    │    └── ⚙️ [BE]₉․₁․₁․₁: `GET /api/contacts` & `GET /api/groups`
│    │         └── 🗄️ [DB]₉․₁․₁․₁․₁: `contacts` & `groups` Tables in `database.json`
│
├── 💼 [BR]₁₀: Safe Zones & CIDR Perimeter Whitelist
│    ├── 🖱️ [EL]₁₀․₁: IP & Subnet Firewall Rule Affordance
│    │    ├── 🖥️ [FE]₁₀․₁․₁: CIDR Mask Form Field & Quick Add Modal
│    │    └── ⚙️ [BE]₁₀․₁․₁․₁: `POST /api/safe-zones` (BFR16: Validate IP / CIDR format; BFR17: Reject duplicate rules)
│    │         └── 🗄️ [DB]₁₀․₁․₁․₁․₁: `safeZones` Array
│
├── 💼 [BR]₁₁: Security Guardians & Admin Tech Roster
│    ├── 🖱️ [EL]₁₁․₁: Emergency Access Guardian Affordance
│    │    ├── 🖥️ [FE]₁₁․₁․₁: Guardian Card List & Multi-Factor Approval Trigger
│    │    └── ⚙️ [BE]₁₁․₁․₁․₁: `GET /api/guardians` & `POST /api/guardians`
│    │         └── 🗄️ [DB]₁₁․₁․₁․₁․₁: `guardians` Array
│
├── 💼 [BR]₁₂: Notification Center & Security Alert Dispatcher
│    ├── 🖱️ [EL]₁₂․₁: Real-Time Security Alert Stream
│    │    ├── 🖥️ [FE]₁₂․₁․₁: Toast Dispatcher & Notification Badge Counter
│    │    └── ⚙️ [BE]₁₂․₁․₁․₁: `GET /api/notifications` & `DELETE /api/notifications/:id`
│    │         └── 🗄️ [DB]₁₂․₁․₁․₁․₁: `notifications` Queue
│
├── 💼 [BR]₁₃: Device Health & Hardware Telemetry
│    ├── 🖱️ [EL]₁₃․₁: Live Hardware Vitals HUD
│    │    ├── 🖥️ [FE]₁₃․₁․₁: CPU Cores %, RAM Total/Free/Used, Uptime, NIC Cards
│    │    └── ⚙️ [BE]₁₃․₁․₁․₁: `GET /api/system-telemetry` Hardware Monitor Service
│    │         └── 🗄️ [DB]₁₃․₁․₁․₁․₁: OS Level Probe (`os.cpus()`, `os.totalmem()`, `os.networkInterfaces()`)
│
├── 💼 [BR]₁₄: Operator Profile & Keyring
│    ├── 🖱️ [EL]₁₄․₁: Operator Identity & Security Clearance Affordance
│    │    ├── 🖥️ [FE]₁₄․₁․₁: Call Sign Input, Organization, Role Dropdown, Save Profile
│    │    └── ⚙️ [BE]₁₄․₁․₁․₁: `PUT /api/settings` Profile Persistence
│    │         └── 🗄️ [DB]₁₄․₁․₁․₁․₁: `settings.profile` Store & LocalStorage Mirror
│
├── 💼 [BR]₁₅: System Settings & Settings Studio
│    ├── 🖱️ [EL]₁₅․₁: AnyDesk 10-Tab Preference Studio
│    │    ├── 🖥️ [FE]₁₅․₁․₁: Tab Navigation (General, Security, Privacy, Display, Audio, Connection, Cloud)
│    │    └── ⚙️ [BE]₁₅․₁․₁․₁: `GET /api/settings` & `PUT /api/settings`
│    │         └── 🗄️ [DB]₁₅․₁․₁․₁․₁: `settings` Root Object in `database.json`
│
├── 💼 [BR]₁₆: Privacy Controls & Security Governance
│    ├── 🖱️ [EL]₁₆․₁: Dynamic Cryptographic OTP Passcode Rotation
│    │    ├── 🖥️ [FE]₁₆․₁․₁: Live OTP Display & "Rotate Passcode" Button (FR27: Instant crypto token generation)
│    │    └── ⚙️ [BE]₁₆․₁․₁․₁: `POST /api/security/rotate-otp` & `GET /api/security/current-otp`
│    │         └── 🗄️ [DB]₁₆․₁․₁․₁․₁: `settings.access.currentOTP` Store
│    └── 🖱️ [EL]₁₆․₂: Privacy Screen Curtain (Host Blackout)
│         ├── 🖥️ [FE]₁₆․₂․₁: Toggle Button with Reactive Badge (Curtain Active / Inactive)
│         └── ⚙️ [BE]₁₆․₂․₁․₁: `POST /api/privacy/curtain/toggle` & `GET /api/privacy/curtain/status`
│              └── 🗄️ [DB]₁₆․₂․₁․₁․₁: In-Memory `relayCurtains` Map & Host Input Queue
│
├── 💼 [BR]₁₇: Server Admin & Multi-Engine Switcher
│    ├── 🖱️ [EL]₁₇․₁: Open-Source Engine Toggle Affordance
│    │    ├── 🖥️ [FE]₁₇․₁․₁: 1-Click Engine Selector (Sunshine, RustDesk, Guacamole, jDroid-X Relay)
│    │    └── ⚙️ [BE]₁₇․₁․₁․₁: `POST /api/admin/engine/switch` & `GET /api/admin/config`
│    │         └── 🗄️ [DB]₁₇․₁․₁․₁․₁: `serverConfig.activeEngine` in `database.json`
│
├── 💼 [BR]₁₈: User Manual & Help Diagnostic Center
│    ├── 🖱️ [EL]₁₈․₁: Interactive Documentation & Keyboard Shortcuts
│    │    ├── 🖥️ [FE]₁₈․₁․₁: Accordion Manual & Diagnostic Test Wizard
│    │    └── ⚙️ [BE]₁₈․₁․₁․₁: Static Markdown / HTML Doc Loader & `/api/system/diagnostics`
│    │         └── 🗄️ [DB]₁₈․₁․₁․₁․₁: Embedded Assets & Runtime Diagnostic Telemetry
│
├── 💼 [BR]₁₉: Per-Tab Browser Identity & Multi-Desk Collision Guard
│    ├── 🖱️ [EL]₁₉․₁: Isolated Browser Tab Desk ID & Anti-Mirror Loopback Guard
│    │    ├── 🖥️ [FE]₁₉․₁․₁: `#desk-id-display` Per-Tab ID (`sessionStorage` `jdx_tab_desk_id`/`jdx_tab_passcode`) & Same-Host Mirror Guard Toast
│    │    └── ⚙️ [BE]₁₉․₁․₁․₁: `GET /api/hardware-id` (`381-422-623` host-only) vs Ephemeral Peer Registration (`jdroid-x-signaling-service.js`)
│    │         └── 🗄️ [DB]₁₉․₁․₁․₁․₁: Tab `sessionStorage` ↔ In-Memory Signaling Directory (`activeDesks`)
│
├── 💼 [BR]₂₀: Multi-Device Responsive Viewport, Orientation & Ribbon Layout Engine
│    ├── 🖱️ [EL]₂₀․₁: Cross-Device Viewport & Non-Overlapping Ribbon Affordance
│    │    ├── 🖥️ [FE]₂₀․₁․₁: Breakpoints (Mobile/Tablet/Laptop/4K-100" TV), `#remote-desktop-viewport-box` (`overflow: auto; touch-action: pan-x pan-y`), `#ribbon-btn-native-agent` Pill Fix, `MiniDeskForm.cs` Smart-Fit
│    │    └── ⚙️ [BE]₂₀․₁․₁․₁: Cache-Busted Asset Delivery (`styles.css?v=...`, `app.js?v=...`)
│    │         └── 🗄️ [DB]₂₀․₁․₁․₁․₁: Client `localStorage` Viewport/Zoom Preferences
│
├── 💼 [BR]₂₁: Unified Process Supervision & Single-Port 7700 Ownership
│    ├── 🖱️ [EL]₂₁․₁: Silent Daemon Lifecycle & Cloudflare Tunnel Ingress
│    │    ├── 🖥️ [FE]₂₁․₁․₁: `SplashScreenForm.cs` / `Splash.html` HTTP 200 Readiness Gate
│    │    └── ⚙️ [BE]₂₁․₁․₁․₁: `ProcessSupervisor` (`windowsHide: true`), `server.js` (`15s` Watchdog + `/api/system/heal`), `/api/tunnel/start` (`cloudflared.exe` → `desk.jdroid-x.com`), Outbound Native Companion (`8088`)
│    │         └── 🗄️ [DB]₂₁․₁․₁․₁․₁: `settings.connection.tunnelId` & `getNativePort(db)` / `getTunnelConfig(db)`
│
├── 💼 [BR]₂₂: HITL Permission Profiles, Invite TTL & Relay Stream Gating
│    ├── 🖱️ [EL]₂₂․₁: Zero-Trust Session Handshake & Granular Permission Enforcement
│    │    ├── 🖥️ [FE]₂₂․₁․₁: Incoming Invite Modal (`60s` TTL) & Permission Profile Selector (`views/settings-view.js`)
│    │    └── ⚙️ [BE]₂₂․₁․₁․₁: `POST /api/invites` (No unattended/self-connect bypass, `60s` `expiresAt`), `handleInviteResponse()`, Gated `stream_bin/:targetId` & `files/upload`, `normalizePermissions()`, `routes/settings-permissions-routes.js`
│    │         └── 🗄️ [DB]₂₂․₁․₁․₁․₁: Master (`settings`, `permission_profiles`) ↔ Sub-Master (`activeDesks`) ↔ Transaction (`sessions`, `logs`)
│
└── 💼 [BR]₂₃: Modular OOPS MVC & Cross-Runtime DB Integrity
     ├── 🖱️ [EL]₂₃․₁: Node.js ↔ C# Shared Persistence & Strangler MVC Boundaries
     │    ├── 🖥️ [FE]₂₃․₁․₁: Modular Views (`views/console-view.js`, `views/settings-view.js`, `views/viewport-view.js`) & `controllers/app-controller.js`
     │    └── ⚙️ [BE]₂₃․₁․₁․₁: `routes/*.js` (5), `models/*.js` (4), `controllers/session-controller.js`, `services/ui-components.js`, Non-Blocking `readDB`/`writeDB`
     │         └── 🗄️ [DB]₂₃․₁․₁․₁․₁: `models/db-context.js` (`normalizeRelationalCollections`) ↔ `Native/1_Models/DatabaseContext.cs` (`_preservedExtraKeys` + Atomic `.cs_tmp_` Write)
```

---

## 4. Implementation Details & Fixes Applied

### A. Enhanced `SplashScreenForm.cs`
- Injected `using System.Net;` and implemented `ProbeHttpEndpoint(url, timeoutMs)` for true public edge ingress verification (`https://desk.jdroid-x.com/api/health`).
- Implemented `HasHostServiceFiles()` to determine whether the running machine is a **Primary Host Node** (`server.js` + `cloudflared.exe` present) or a **Standalone Client Node** (only `jDroid-X-Desk.exe` present).
- **Scenario 1 Execution**: Client nodes display `desk.jdroid-x.com is not active and relevant service files not found` and enter an asynchronous polling loop waiting for the central host to come online.
- **Scenario 2 Execution**: Host nodes display `Primary Host Detected: Starting required background services...`, check if processes are already running to prevent duplicates, and launch Node.js and Cloudflare Tunnel silently (`CreateNoWindow = true`, `WindowStyle = ProcessWindowStyle.Hidden`).
- Resolves Cloudflare Error 1033 automatically upon host startup.

### B. Native Compilation & Signing
- Executed `compile_native.bat`.
- Binary: `jDroid-X-Desk.exe` generated with 0 errors and signed with Authenticode certificate `jDroid-X Studio Enterprise`.

---

## 5. Verification Matrix (`node test.js`)
- Full test suite executed: **256 PASSED, 0 FAILED** (100% Green).
- Live health probes, signaling directory, download endpoints, and STUN clusters verified operational.
