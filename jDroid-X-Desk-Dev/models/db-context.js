/**
 * jDroid-X-Desk OOPS MVC Data Context (models/db-context.js)
 * Master Database Adapter, Schema Validator, Log Purging & JSON Store Interface
 */

const fs = require('fs');
const path = require('path');

const ROOT_DIR = path.resolve(__dirname, '..');
const APP_ENV = String(process.env.APP_ENV || '').trim().toLowerCase() ||
    (fs.existsSync(path.join(ROOT_DIR, 'compile_native.bat')) ? 'development' : 'production');
const IS_DEV_WORKSPACE = (APP_ENV === 'development' || APP_ENV === 'test');
const LOCAL_APP_DATA_DIR = process.env.LOCALAPPDATA
    ? path.join(process.env.LOCALAPPDATA, 'jDroid-X-Desk')
    : null;
const LOCAL_APP_DATA_DB = LOCAL_APP_DATA_DIR
    ? path.join(LOCAL_APP_DATA_DIR, 'database.json')
    : null;
const ROOT_DB_PATH = path.join(ROOT_DIR, 'database.json');
// SSOT: Production installs ALWAYS share %LocalAppData%\jDroid-X-Desk\database.json with C# Native DatabaseContext;
// dev workspace shares ROOT_DIR\database.json across both Node.js and Native.
if (!IS_DEV_WORKSPACE && LOCAL_APP_DATA_DB && !fs.existsSync(LOCAL_APP_DATA_DB)) {
    try {
        if (!fs.existsSync(LOCAL_APP_DATA_DIR)) fs.mkdirSync(LOCAL_APP_DATA_DIR, { recursive: true });
        if (fs.existsSync(ROOT_DB_PATH)) fs.copyFileSync(ROOT_DB_PATH, LOCAL_APP_DATA_DB);
    } catch (_) {}
}
const DB_PATH = (!IS_DEV_WORKSPACE && LOCAL_APP_DATA_DB)
    ? LOCAL_APP_DATA_DB
    : ROOT_DB_PATH;
const MODELS_DB_PATH = path.join(__dirname, 'database.json');

function getDynamicAppVersion() {
    try {
        const verPath = path.join(ROOT_DIR, 'version.json');
        if (fs.existsSync(verPath)) {
            const vData = JSON.parse(fs.readFileSync(verPath, 'utf8').replace(/^\uFEFF/, ''));
            if (vData && vData.version) return String(vData.version).trim();
        }
    } catch (_) {}
    return '0.0.0.0';
}

const LEASE_DEFAULTS = Object.freeze({
    wsHeartbeatSec: 60,
    wsIdleTtlSec: 150,
    activeSessionHeartbeatSec: 15,
    activeSessionTtlSec: 45,
    leaseRenewIntervalMs: 30000,
    leaseTtlMs: 90000,
    staleReconcileMs: 120000,
    driveFlushIntervalSec: 300
});

const defaultUserProfile = process.env.USERPROFILE || 'C:\\Users\\Public';
const defaultAppData = process.env.APPDATA || path.join(defaultUserProfile, 'AppData', 'Roaming');

const DEFAULT_SETTINGS = {
    schemaVersion: 2,
    pingThresholdMs: 100,
    downloadThresholdMBs: 1.0,
    toastDurationMs: 4000,
    defaultAccessLevel: 'Standard',
    theme: 'light',
    networkBaseline: '4G/5G Auto',
    autoStartup: false,
    jarvisTelemetry: true,
    language: 'autoselect',
    general: {
        hideLocalTaskbar: false,
        requestComment: false,
        openAddressBookOnStartup: false,
        showAcceptWindowOnChat: false,
        showPopupsForInvites: true,
        soundOnIncoming: false,
        transmitHotkeys: true,
        screenshotPath: path.join(defaultUserProfile, 'Pictures', 'jDroid-X'),
        chatLogPath: path.join(defaultAppData, 'jDroid-X', 'chat'),
        onlineStatusVisibility: true,
        allowDataCollection: false,
        startupMode: 'mini',
        lastConnectedDeskId: '',
        recentDeskIds: [],
        deletedWorkstations: [],
        githubDownloadUrl: 'https://github.com/jDroid-X/jDroid-X-Desk/raw/main/jDroid-X-Desk.exe',
        nativeCompanionPort: 8088,
        targetReleaseVersion: getDynamicAppVersion()
    },
    connection: {
        allowDirectConnections: true,
        directConnections: true,
        localPort: 7700,
        relayPort: 8088,
        relayServer: 'https://desk.jdroid-x.com',
        customDomain: 'https://desk.jdroid-x.com',
        portalUrl: 'https://www.jdroid-x.com',
        tunnelPort: 7700,
        tunnelId: 'ad79a58a-f017-49a0-a560-7f654565a482',
        discoveryPort: 8089,
        p2pUdpPort: 8090,
        lanDiscovery: true,
        proxyMode: 'detect',
        proxyType: 'HTTP(S)',
        proxyAddress: '',
        proxyPort: '',
        proxyAuthMode: 'ntlm',
        proxyUsername: '',
        proxyPassword: '',
        stunServers: [
            'stun:stun.l.google.com:19302',
            'stun:stun1.l.google.com:19302',
            'stun:stun.cloudflare.com:3478'
        ],
        p2pPortRange: '50001-50003'
    },
    cloud: {
        firebase: {
            apiKey: '',
            appId: '',
            projectId: '',
            dbUrl: '',
            messagingSenderId: ''
        }
    },
    wakeOnLan: {
        mode: 'enabled',
        authorizedClients: []
    },
    screenRecording: {
        enabled: true,
        recordingPath: path.join(defaultUserProfile, 'Videos', 'jDroid-X', 'recordings'),
        audioInput: 'default',
        micInput: 'default'
    },
    access: {
        interactiveAccess: 'open_only',
        unattendedPassword: '',
        allowSaveLoginTokens: true,
        enable2FA: false,
        aclEnabled: false,
        aclAddresses: [],
        localDiscovery: true,
        excludeFromDiscovery: false,
        autoDisconnectMinutes: 10,
        unattendedAccess: false,
        autoAcceptTrustedPeers: true,
        trustedViewerIds: [],
        keyDedupMs: 25,
        connectTimeoutSeconds: 45
    },
    permissions: {
        globalPrint: true,
        globalSyncClipboard: true,
        globalSyncClipboardFiles: true,
        globalLockOnEnd: false,
        activeProfile: 'Default'
    },
    privacy: {
        screenFrameEnabled: false,
        screenFrameColor: '#ff6666',
        screenFrameOpacity: 50,
        screenFrameWidth: 5
    },
    display: {
        quality: 'best_quality',
        visualHelpers: 'show_on_movement',
        followCursor: false,
        followWindowFocus: false,
        showSizeHelper: false,
        viewMode: 'optimize_shrink',
        edgeScrolling: false,
        fullScreenMode: 'automatic',
        hardwareAcceleration: 'direct3d',
        use16BitRenderer: false,
        rememberPerDesk: true,
        defaultDeskConnectionType: 'primary',
        promptDeskTypeOnConnect: true,
        rememberDeskTypePerDevice: true,
        deviceDeskProfiles: {},
        mobileBreakpointPx: 520,
        tabletBreakpointPx: 768,
        defaultTouchMode: 'direct',
        touchLongPressMs: 520,
        touchMoveThresholdPx: 10,
        trackpadSensitivity: 1.6,
        touchMoveThrottleMs: 25,
        pinchMaxZoom: 3.0,
        autoHideNavInLandscapeStream: true,
        groupProfiles: {},
        cloudMaxWidthPx: 1280,
        cloudJpegQuality: 45
    },
    security: {
        otpPrefix: 'JDX-',
        otpLength: 8,
        curtainEnabledOnUnattended: false,
        maxFailedAttempts: 5,
        lockoutMs: 900000,
        leaseTtlMs: LEASE_DEFAULTS.leaseTtlMs,
        leaseRenewIntervalMs: LEASE_DEFAULTS.leaseRenewIntervalMs,
        staleReconcileMs: LEASE_DEFAULTS.staleReconcileMs,
        strictWanLease: false,
        allowLanOrigins: true,
        trustedLanOrigins: 'localhost,127.0.0.1,.local,192.168.,10.,172.16.,100.'
    },
    signalingEdge: {
        activeProvider: 'native_p2p_tunnel',
        fallbackOrder: ['lan', 'p2p', 'cloudflare_tunnel', 'optional_relay'],
        devEdgeUrl: 'https://desk-dev.jdroid-x.com',
        prdEdgeUrl: 'https://desk.jdroid-x.com',
        wsHeartbeatSec: LEASE_DEFAULTS.wsHeartbeatSec,
        wsIdleTtlSec: LEASE_DEFAULTS.wsIdleTtlSec,
        activeSessionHeartbeatSec: LEASE_DEFAULTS.activeSessionHeartbeatSec,
        activeSessionTtlSec: LEASE_DEFAULTS.activeSessionTtlSec
    },
    driveSync: {
        enabled: false,
        rootFolderName: 'jDroid-X-Desk-Project',
        flushIntervalSec: LEASE_DEFAULTS.driveFlushIntervalSec,
        requireSha256Sidecar: true
    },
    optionalCompute: {
        enabled: false,
        provider: 'kaggle',
        idleSleepMinutes: 15,
        warnBeforeSleepMinutes: 14,
        circuitBreakerMaxFails: 3
    },
    audio: {
        transmission: 'audio_output',
        outputDevice: 'default',
        exclusivePlayback: false
    },
    recording: {
        autoRecordIncoming: false,
        autoRecordOutgoing: false,
        sessionRecordPath: path.join(defaultUserProfile, 'Videos', 'jDroid-X')
    },
    printer: {
        incomingPrintJobs: 'default_printer',
        autoPrint: false
    },
    fleet: {
        batchLimit: 8,
        enableExpandableDetails: true,
        autoRefreshSeconds: 15
    },
    history: {
        batchLimit: 10,
        retentionDays: 7,
        autoPurgeOldLogs: true
    },
    account: {
        email: '',
        licenseKey: 'free-1',
        licenseType: 'Free Non-Commercial'
    }
};

const DEFAULT_SERVER_CONFIG = {
    activeEngine: 'jdroidRelay',
    processingLimits: {
        maxConcurrentSessions: 10,
        bandwidthLimitMbps: 50,
        maxFps: 60,
        idleTimeoutMinutes: 15,
        logRetentionDays: 7,
        hardwareAcceleration: 'nvenc_cuda'
    },
    engines: {
        rustdesk: {
            id: 'rustdesk',
            name: 'jDroid-X RustDesk P2P (rustdesk/rustdesk)',
            type: 'Direct Match P2P Engine',
            version: 'v1.3.x',
            enabled: true,
            status: 'Ready',
            probePort: 21116,
            description: 'Direct peer-to-peer streaming with built-in STUN/TURN rendezvous encryption.',
            binaryStream: true,
            cudaActive: true,
            manualConfigRequired: 'Zero manual config. Runs automatically out-of-the-box.'
        },
        sunshine: {
            id: 'sunshine',
            name: 'jDroid-X Sunshine & Moonlight (LizardByte/Sunshine)',
            type: 'Direct GPU VRAM Capture Engine',
            version: 'v0.23.x',
            enabled: true,
            status: 'Active jDroid-Engine',
            probePort: 47990,
            description: 'Sub-5ms ultra low-latency game & workstation streaming via NVENC/DirectX Desktop Duplication.',
            binaryStream: true,
            cudaActive: true,
            manualConfigRequired: '1-time Web GUI admin user setup & 4-digit PIN pairing.'
        },
        guacamole: {
            id: 'guacamole',
            name: 'jDroid-X Guacamole HTML5 Gateway (apache/guacamole-server)',
            type: 'Clientless Web Browser Engine',
            version: 'v1.5.x',
            enabled: true,
            status: 'Ready',
            probePort: 8080,
            description: 'Zero-install browser remote access supporting RDP, VNC, and SSH over WebSockets.',
            binaryStream: true,
            cudaActive: false,
            manualConfigRequired: 'Docker container or Tomcat server required for full web client gateway.'
        },
        jdroidRelay: {
            id: 'jdroidRelay',
            name: 'jDroid-X Google Colab Cloud Relay',
            type: 'High-Bandwidth Cloud Relay Engine',
            version: 'v3.0.x',
            enabled: true,
            status: 'Ready',
            probePort: 8088,
            description: 'Google Colab NVIDIA T4 GPU-accelerated cloud relay bridging NAT & firewalls.',
            binaryStream: true,
            cudaActive: true,
            manualConfigRequired: 'Zero manual config. Runs automatically out-of-the-box with Cloudflare tunnel.'
        }
    }
};

const DEFAULT_SCHEMA = {
    safeZones: [
        { id: "SZ-01", name: "Corporate HQ Subnet", ip: "192.168.1.0/24" },
        { id: "SZ-02", name: "Secure VPN Perimeter", ip: "10.0.0.0/16" }
    ],
    groups: [
        { id: "grp-1", name: "Core Workstations", description: "Primary enterprise production nodes", members: 2 },
        { id: "grp-2", name: "Field Fleet", description: "Mobile client workstations and support endpoints", members: 1 }
    ],
    sessions: [],
    sessions_active: [],
    sessions_history: [],
    clients: [],
    certificates: [],
    permission_profiles: [
        { id: "prof-full", name: "Full Control", allowInput: true, allowClipboard: true, allowAudio: true, allowFiles: true, lockLocalInput: false },
        { id: "prof-screen-only", name: "View Only", allowInput: false, allowClipboard: false, allowAudio: true, allowFiles: false, lockLocalInput: false }
    ],
    file_transfers: [],
    chat_messages: [],
    invitation_tokens: [],
    invites: [],
    devices: [
        { id: "dev-1", name: "HQ Primary Workstation", ip: "192.168.1.44", groupId: "grp-1", group: "Core Workstations", status: "ONLINE", accessLevel: "Admin" },
        { id: "dev-2", name: "Lab Render Station", ip: "192.168.1.105", groupId: "grp-1", group: "Core Workstations", status: "ONLINE", accessLevel: "Full Control" },
        { id: "dev-3", name: "Field Mobile Node", ip: "10.0.4.120", groupId: "grp-2", group: "Field Fleet", status: "STANDBY", accessLevel: "Standard" }
    ],
    guardians: [
        { id: "grd-1", name: "jDroid-X Systems Architect", role: "Senior Systems Architect (Level 5)", contact: "jeet@jdroid-x.enterprise", status: "Active" },
        { id: "grd-2", name: "Enterprise Security Auditor", role: "Security & Compliance Officer", contact: "sec-ops@jdroid-x.enterprise", status: "Active" }
    ],
    contacts: [
        { id: "cnt-1", name: "Lead Architect JEET", remoteId: "984-102-391", groupId: "grp-1", group: "Core Workstations" },
        { id: "cnt-2", name: "Support Specialist Alpha", remoteId: "520-310-884", groupId: "grp-2", group: "Field Fleet" }
    ],
    notifications: [
        { id: "notif-1", title: "System Security Baseline Verified", message: "All workstations running AES-GCM-256 encrypted peer-to-peer tunnels.", type: "success", read: false, timestamp: "2026-10-16T15:20:00.000Z" },
        { id: "notif-2", title: "Google Colab Relay Standby", message: "Cloud relay bridge available for high-bandwidth remote screen acceleration.", type: "info", read: true, timestamp: "2026-10-16T14:45:00.000Z" }
    ],
    settings: DEFAULT_SETTINGS,
    serverConfig: DEFAULT_SERVER_CONFIG,
    logs: []
};

const RETENTION_MS = 7 * 24 * 60 * 60 * 1000; // 7 Days in Milliseconds
const MAX_LOGS_COUNT = 150; // Ring-buffer cap to keep database.json lean
const MAX_SESSIONS_COUNT = 150;
const MAX_TRANSFERS_COUNT = 100;
const BACKUP_DIR = path.join(ROOT_DIR, 'backups', 'database');
const MAX_REGULATORY_BACKUPS = 3; // Keep maximum 3 historical snapshots

function purgeOldLogs(db) {
    if (!Array.isArray(db.logs)) return false;
    const cutoff = Date.now() - RETENTION_MS;
    const initialLen = db.logs.length;
    let filtered = db.logs.filter(l => {
        const t = new Date(l.timestamp).getTime();
        return !isNaN(t) && t >= cutoff;
    });
    if (filtered.length > MAX_LOGS_COUNT) {
        filtered = filtered.slice(-MAX_LOGS_COUNT);
    }
    db.logs = filtered;
    return db.logs.length !== initialLen;
}

function writeDB(data) {
    if (data && typeof data === 'object') {
        if (Array.isArray(data.logs) && data.logs.length > MAX_LOGS_COUNT) {
            data.logs = data.logs.slice(-MAX_LOGS_COUNT);
        }
        if (Array.isArray(data.sessions) && data.sessions.length > MAX_SESSIONS_COUNT) {
            data.sessions = data.sessions.slice(-MAX_SESSIONS_COUNT);
        }
        if (Array.isArray(data.file_transfers) && data.file_transfers.length > MAX_TRANSFERS_COUNT) {
            data.file_transfers = data.file_transfers.slice(0, MAX_TRANSFERS_COUNT);
        }
    }
    const tmpPath = DB_PATH + '.tmp_' + process.pid + '_' + Date.now();
    try {
        const jsonStr = JSON.stringify(data, null, 2);
        fs.writeFileSync(tmpPath, jsonStr, 'utf8');
        let renamed = false;
        for (let attempt = 0; attempt < 5; attempt++) {
            try {
                fs.renameSync(tmpPath, DB_PATH);
                renamed = true;
                break;
            } catch (renameErr) {
                if (renameErr.code !== 'EPERM' && renameErr.code !== 'EBUSY') {
                    throw renameErr;
                }
                const waitUntil = Date.now() + 25;
                while (Date.now() < waitUntil) {}
            }
        }
        if (!renamed) {
            fs.copyFileSync(tmpPath, DB_PATH);
            try { fs.unlinkSync(tmpPath); } catch (_) {}
        }
    } catch (e) {
        if (fs.existsSync(tmpPath)) { try { fs.unlinkSync(tmpPath); } catch (_) {} }
        throw e;
    }
}

function getNativePort(db) {
    const d = db || {};
    return (d.settings && d.settings.connection && d.settings.connection.relayPort)
        || (d.settings && d.settings.general && d.settings.general.nativeCompanionPort)
        || 8088;
}

function getTunnelConfig(db) {
    const d = db || {};
    const conn = (d.settings && d.settings.connection) || {};
    return {
        tunnelId: conn.tunnelId || 'ad79a58a-f017-49a0-a560-7f654565a482',
        tunnelPort: conn.tunnelPort || process.env.PORT || 7700,
        customDomain: conn.customDomain || 'https://desk.jdroid-x.com'
    };
}

function normalizeRelationalCollections(parsed) {
    let changed = false;
    // Sync active/history session projections without duplicating records
    if (Array.isArray(parsed.sessions)) {
        if (Array.isArray(parsed.sessions_active) && parsed.sessions_active.length > 0) {
            for (const s of parsed.sessions_active) {
                if (s && s.id && !parsed.sessions.some(x => x.id === s.id)) {
                    parsed.sessions.push(s);
                    changed = true;
                }
            }
        }
        if (Array.isArray(parsed.sessions_history) && parsed.sessions_history.length > 0) {
            for (const s of parsed.sessions_history) {
                if (s && s.id && !parsed.sessions.some(x => x.id === s.id)) {
                    parsed.sessions.push(s);
                    changed = true;
                }
            }
        }
    }
    if (Array.isArray(parsed.invites) && Array.isArray(parsed.invitation_tokens) && parsed.invitation_tokens.length > 0) {
        for (const tok of parsed.invitation_tokens) {
            if (tok && tok.id && !parsed.invites.some(i => i.id === tok.id)) {
                parsed.invites.push(tok);
                changed = true;
            }
        }
    }
    // Relational Integrity Guard: Ensure every device belongs to a valid groupId and update member counts
    if (Array.isArray(parsed.devices) && Array.isArray(parsed.groups) && parsed.groups.length > 0) {
        const fallbackGrp = parsed.groups[0];
        for (const d of parsed.devices) {
            if (!d) continue;
            const grpById = d.groupId ? parsed.groups.find(g => g.id === d.groupId) : null;
            const grpByName = !grpById && d.group ? parsed.groups.find(g => g.name === d.group) : null;
            const resolved = grpById || grpByName || fallbackGrp;
            if (resolved) {
                if (d.groupId !== resolved.id) { d.groupId = resolved.id; changed = true; }
                if (d.group !== resolved.name) { d.group = resolved.name; changed = true; }
            }
        }
        for (const g of parsed.groups) {
            const count = parsed.devices.filter(d => d && d.groupId === g.id).length;
            if (g.members !== count) { g.members = count; changed = true; }
        }
    }

    // Reconcile stale ACTIVE sessions whose lease expired > 2 minutes ago
    const nowMs = Date.now();
    const nowIso = new Date(nowMs).toISOString();
    const staleThresholdMs = 120 * 1000;
    if (Array.isArray(parsed.sessions_active)) {
        if (!Array.isArray(parsed.sessions_history)) parsed.sessions_history = [];
        const stillActive = [];
        for (const s of parsed.sessions_active) {
            if (!s || !s.id) { changed = true; continue; }
            const isExpired = (s.leaseExpiresAt && nowMs > (s.leaseExpiresAt + staleThresholdMs)) ||
                (!s.leaseExpiresAt && s.startedAt && (nowMs - Date.parse(s.startedAt)) > 24 * 60 * 60 * 1000);
            if (isExpired) {
                s.status = 'Expired';
                s.endedAt = s.endedAt || nowIso;
                if (!parsed.sessions_history.some(h => h && h.id === s.id)) {
                    parsed.sessions_history.push(s);
                }
                if (Array.isArray(parsed.sessions)) {
                    const mainIdx = parsed.sessions.findIndex(x => x && x.id === s.id);
                    if (mainIdx !== -1) {
                        parsed.sessions[mainIdx].status = 'Expired';
                        parsed.sessions[mainIdx].endTime = parsed.sessions[mainIdx].endTime || nowIso;
                    }
                }
                changed = true;
            } else {
                stillActive.push(s);
            }
        }
        if (stillActive.length !== parsed.sessions_active.length) {
            parsed.sessions_active = stillActive;
            changed = true;
        }
    }
    if (Array.isArray(parsed.sessions)) {
        for (const s of parsed.sessions) {
            if (!s || s.status !== 'ACTIVE') continue;
            const isExpired = (s.leaseExpiresAt && nowMs > (s.leaseExpiresAt + staleThresholdMs)) ||
                (!s.leaseExpiresAt && (!s.startTime && !s.startedAt));
            if (isExpired) {
                s.status = 'Expired';
                s.endTime = s.endTime || s.endedAt || nowIso;
                changed = true;
            }
        }
    }

    // Expire stale PENDING invites past expiresAt or > 1 hour old
    if (Array.isArray(parsed.invites)) {
        for (const inv of parsed.invites) {
            if (!inv || inv.status !== 'PENDING') continue;
            const createdMs = inv.createdAt ? Date.parse(inv.createdAt) : 0;
            const isExp = (inv.expiresAt && nowMs > inv.expiresAt) || (!inv.expiresAt && (!createdMs || (nowMs - createdMs) > 3600000));
            if (isExp) {
                inv.status = 'EXPIRED';
                inv.respondedAt = inv.respondedAt || nowIso;
                changed = true;
            }
        }
    }

    // Do not persist machine-specific folder paths in shared database.json (resolve dynamically via ROOT_DIR)
    if (parsed.settings && parsed.settings.connection) {
        if (parsed.settings.connection.localInstalledFolder && parsed.settings.connection.localInstalledFolder !== ROOT_DIR + path.sep) {
            parsed.settings.connection.localInstalledFolder = '';
            changed = true;
        }
        if (parsed.settings.connection.localRelayScriptPath && !parsed.settings.connection.localRelayScriptPath.startsWith(ROOT_DIR)) {
            parsed.settings.connection.localRelayScriptPath = '';
            changed = true;
        }
    }

    // Purge malformed null log entries
    if (Array.isArray(parsed.logs)) {
        const cleanLogs = parsed.logs.filter(l => l && (l.type || l.action || l.msg || l.url || l.details));
        if (cleanLogs.length !== parsed.logs.length) {
            parsed.logs = cleanLogs;
            changed = true;
        }
    }
    return changed;
}

function getAppVersion(db) {
    try {
        const vjPath = path.join(ROOT_DIR, 'version.json');
        if (fs.existsSync(vjPath)) {
            const parsed = JSON.parse(fs.readFileSync(vjPath, 'utf8'));
            if (parsed && parsed.version) return String(parsed.version).trim();
        }
    } catch (_) {}
    if (db && db.settings && db.settings.general && db.settings.general.targetReleaseVersion) {
        return String(db.settings.general.targetReleaseVersion).trim();
    }
    return getDynamicAppVersion();
}

function validateSettings(settings) {
    const errors = [];
    if (!settings || typeof settings !== 'object') {
        return { valid: false, errors: ['settings must be an object'] };
    }
    const sec = settings.security || {};
    if (typeof sec.leaseTtlMs === 'number' && typeof sec.leaseRenewIntervalMs === 'number' && sec.leaseRenewIntervalMs >= sec.leaseTtlMs) {
        errors.push('security.leaseRenewIntervalMs must be less than security.leaseTtlMs');
    }
    if (typeof sec.maxFailedAttempts === 'number' && sec.maxFailedAttempts < 1) {
        errors.push('security.maxFailedAttempts must be >= 1');
    }
    const ds = settings.driveSync || {};
    if (ds.flushIntervalSec !== undefined && Number(ds.flushIntervalSec) < 30) {
        errors.push('driveSync.flushIntervalSec must be >= 30');
    }
    const oc = settings.optionalCompute || {};
    if (oc.idleSleepMinutes !== undefined && Number(oc.idleSleepMinutes) < 1) {
        errors.push('optionalCompute.idleSleepMinutes must be >= 1');
    }
    return { valid: errors.length === 0, errors };
}

function deleteWorkstationCascade(db, idOrKey, options = {}) {
    if (!db || !idOrKey) return { removed: false, tokens: [] };
    const clean = String(idOrKey).trim();
    const digits = clean.replace(/\D/g, '');
    const tokens = new Set([clean.toLowerCase()]);
    if (digits) tokens.add(digits);
    if (options.remoteId) {
        const r = String(options.remoteId).trim();
        tokens.add(r.toLowerCase());
        if (r.replace(/\D/g, '')) tokens.add(r.replace(/\D/g, ''));
    }
    if (options.ip) tokens.add(String(options.ip).trim().toLowerCase());

    const matchesToken = (val) => {
        if (!val) return false;
        const s = String(val).trim().toLowerCase();
        if (tokens.has(s)) return true;
        const d = s.replace(/\D/g, '');
        return d.length > 0 && tokens.has(d);
    };

    let modified = false;
    if (Array.isArray(db.devices)) {
        const before = db.devices.length;
        db.devices = db.devices.filter(d => {
            if (!d) return false;
            const hit = matchesToken(d.id) || matchesToken(d.remoteId) || matchesToken(d.ip);
            if (hit) {
                if (d.id) tokens.add(String(d.id).toLowerCase());
                if (d.remoteId) tokens.add(String(d.remoteId).toLowerCase());
                if (d.ip) tokens.add(String(d.ip).toLowerCase());
            }
            return !hit;
        });
        if (db.devices.length !== before) modified = true;
    }

    if (Array.isArray(db.contacts)) {
        const before = db.contacts.length;
        db.contacts = db.contacts.filter(c => c && !matchesToken(c.id) && !matchesToken(c.remoteId));
        if (db.contacts.length !== before) modified = true;
    }

    if (Array.isArray(db.groups) && Array.isArray(db.devices)) {
        db.groups.forEach(g => {
            if (g) g.members = db.devices.filter(d => d && d.groupId === g.id).length;
        });
    }

    const purgeTrail = Boolean(options.purgeTrail);
    const nowIso = new Date().toISOString();
    const matchesSession = (s) => s && (matchesToken(s.targetId) || matchesToken(s.remoteId) || matchesToken(s.sourceId) || matchesToken(s.deviceId));

    if (Array.isArray(db.sessions_active)) {
        if (!Array.isArray(db.sessions_history)) db.sessions_history = [];
        const keepActive = [];
        for (const s of db.sessions_active) {
            if (matchesSession(s)) {
                modified = true;
                if (!purgeTrail) {
                    s.status = 'Closed (Device Removed)';
                    s.endedAt = s.endedAt || nowIso;
                    if (!db.sessions_history.some(h => h && h.id === s.id)) db.sessions_history.push(s);
                }
            } else {
                keepActive.push(s);
            }
        }
        db.sessions_active = keepActive;
    }

    if (Array.isArray(db.sessions)) {
        if (purgeTrail) {
            const before = db.sessions.length;
            db.sessions = db.sessions.filter(s => !matchesSession(s));
            if (db.sessions.length !== before) modified = true;
        } else {
            db.sessions.forEach(s => {
                if (matchesSession(s) && s.status === 'ACTIVE') {
                    s.status = 'Closed (Device Removed)';
                    s.endTime = s.endTime || s.endedAt || nowIso;
                    modified = true;
                }
            });
        }
    }

    if (purgeTrail && Array.isArray(db.sessions_history)) {
        const before = db.sessions_history.length;
        db.sessions_history = db.sessions_history.filter(s => !matchesSession(s));
        if (db.sessions_history.length !== before) modified = true;
    }

    if (Array.isArray(db.invites)) {
        if (purgeTrail) {
            const before = db.invites.length;
            db.invites = db.invites.filter(i => i && !matchesToken(i.targetId) && !matchesToken(i.sourceId));
            if (db.invites.length !== before) modified = true;
        } else {
            db.invites.forEach(i => {
                if (i && (matchesToken(i.targetId) || matchesToken(i.sourceId)) && i.status === 'PENDING') {
                    i.status = 'CANCELLED';
                    i.respondedAt = nowIso;
                    modified = true;
                }
            });
        }
    }

    if (purgeTrail) {
        if (Array.isArray(db.file_transfers)) {
            db.file_transfers = db.file_transfers.filter(f => f && !matchesToken(f.targetId) && !matchesToken(f.sourceId));
        }
        if (Array.isArray(db.chat_messages)) {
            db.chat_messages = db.chat_messages.filter(m => m && !matchesToken(m.targetId) && !matchesToken(m.sourceId));
        }
    }

    if (!db.settings) db.settings = {};
    if (!db.settings.general) db.settings.general = {};
    if (!Array.isArray(db.settings.general.deletedWorkstations)) db.settings.general.deletedWorkstations = [];
    for (const tok of tokens) {
        if (tok === '127.0.0.1' || tok === 'remote node' || tok === 'cloudflare tunnel / relay') continue;
        if (!db.settings.general.deletedWorkstations.some(x => String(x).toLowerCase() === tok)) {
            db.settings.general.deletedWorkstations.push(tok);
            modified = true;
        }
    }

    return { removed: modified, tokens: Array.from(tokens) };
}

let _lastGoodDB = null;

function readDB() {
    if (!fs.existsSync(DB_PATH)) {
        fs.writeFileSync(DB_PATH, JSON.stringify(DEFAULT_SCHEMA, null, 2));
    }
    let parsed = null;
    let lastErr = null;
    for (let attempt = 0; attempt < 3; attempt++) {
        try {
            const raw = fs.readFileSync(DB_PATH, 'utf8');
            if (raw && raw.trim().length > 0) {
                parsed = JSON.parse(raw);
                _lastGoodDB = parsed;
                break;
            }
        } catch (e) {
            lastErr = e;
        }
    }

    if (!parsed) {
        console.warn('[DATABASE READ ERROR]:', lastErr ? lastErr.message : 'Empty read');
        return _lastGoodDB ? JSON.parse(JSON.stringify(_lastGoodDB)) : { ...DEFAULT_SCHEMA };
    }

    try {
        let dirty = false;
        const nonEmptyDefaultCollections = new Set(['groups', 'permission_profiles']);
        for (const key of Object.keys(DEFAULT_SCHEMA)) {
            const isMissing = parsed[key] === undefined || parsed[key] === null;
            const shouldReseedEmpty = nonEmptyDefaultCollections.has(key) && Array.isArray(parsed[key]) && parsed[key].length === 0 && Array.isArray(DEFAULT_SCHEMA[key]) && DEFAULT_SCHEMA[key].length > 0;
            if (isMissing || shouldReseedEmpty) {
                parsed[key] = Array.isArray(DEFAULT_SCHEMA[key]) ? [...DEFAULT_SCHEMA[key]] : { ...DEFAULT_SCHEMA[key] };
                dirty = true;
            }
        }

        // Relational Integrity Self-Healing Guard (OOPS MVC Schema Invariant):
        // Ensure every device with a groupId maps to a registered group
        if (Array.isArray(parsed.devices) && Array.isArray(parsed.groups)) {
            parsed.devices.forEach(d => {
                if (d.groupId && !parsed.groups.some(g => g.id === d.groupId)) {
                    const defaultGroup = DEFAULT_SCHEMA.groups && DEFAULT_SCHEMA.groups.find(g => g.id === d.groupId);
                    if (defaultGroup) {
                        parsed.groups.push({ ...defaultGroup });
                        dirty = true;
                    } else {
                        parsed.groups.push({
                            id: d.groupId,
                            name: d.group || 'Device Group',
                            desc: 'Auto-registered device group',
                            description: 'Auto-registered device group',
                            members: 1
                        });
                        dirty = true;
                    }
                }
            });

            // Synchronize group members counts and normalize desc/description
            parsed.groups.forEach(g => {
                const count = parsed.devices.filter(d => d.groupId === g.id).length;
                if (g.members !== count) { g.members = count; dirty = true; }
                const descStr = g.description || g.desc || '';
                if (!g.description && descStr) { g.description = descStr; dirty = true; }
                if (!g.desc && descStr) { g.desc = descStr; dirty = true; }
            });

            // Synchronize contact group associations
            if (Array.isArray(parsed.contacts)) {
                parsed.contacts.forEach(c => {
                    if (c.group && !c.groupId) {
                        const matched = parsed.groups.find(g => g.name === c.group);
                        if (matched) { c.groupId = matched.id; dirty = true; }
                    } else if (c.groupId && !parsed.groups.some(g => g.id === c.groupId)) {
                        const defaultGroup = DEFAULT_SCHEMA.groups && DEFAULT_SCHEMA.groups.find(g => g.id === c.groupId);
                        if (defaultGroup) {
                            parsed.groups.push({ ...defaultGroup });
                            dirty = true;
                        }
                    }
                });
            }
        }
        if (normalizeRelationalCollections(parsed)) dirty = true;
        if (parsed.settings && parsed.settings.connection) {
            if (!parsed.settings.connection.localPort || parsed.settings.connection.localPort === 7070) {
                parsed.settings.connection.localPort = parsed.settings.connection.tunnelPort || 7700;
                dirty = true;
            }
            if (!parsed.settings.connection.p2pUdpPort || parsed.settings.connection.p2pUdpPort <= 0) {
                parsed.settings.connection.p2pUdpPort = 8090;
                dirty = true;
            }
        }
        // Backfill missing nested display & security keys from DEFAULT_SETTINGS for existing databases
        if (!parsed.settings) { parsed.settings = {}; dirty = true; }
        ['display', 'security'].forEach((section) => {
            if (!parsed.settings[section] || typeof parsed.settings[section] !== 'object') {
                parsed.settings[section] = { ...DEFAULT_SETTINGS[section] };
                dirty = true;
            } else {
                for (const [k, v] of Object.entries(DEFAULT_SETTINGS[section])) {
                    if (parsed.settings[section][k] === undefined) {
                        parsed.settings[section][k] = (v && typeof v === 'object' && !Array.isArray(v)) ? { ...v } : v;
                        dirty = true;
                    }
                }
            }
        });
        if (purgeOldLogs(parsed)) dirty = true;
        if (dirty) writeDB(parsed);
        return parsed;
    } catch (e) {
        console.warn('[DATABASE READ ERROR]:', e.message);
        return { ...DEFAULT_SCHEMA };
    }
}

function pruneRegulatoryBackups() {
    try {
        if (!fs.existsSync(BACKUP_DIR)) return;
        const files = fs.readdirSync(BACKUP_DIR)
            .filter(f => f.startsWith('database_snapshot_') && f.endsWith('.json'))
            .map(f => ({ name: f, time: fs.statSync(path.join(BACKUP_DIR, f)).mtimeMs }))
            .sort((a, b) => b.time - a.time); // Newest first

        if (files.length > MAX_REGULATORY_BACKUPS) {
            const toDelete = files.slice(MAX_REGULATORY_BACKUPS);
            for (const item of toDelete) {
                try {
                    fs.unlinkSync(path.join(BACKUP_DIR, item.name));
                } catch (_) {}
            }
        }
    } catch (_) {}
}

function createDatabaseBackup(triggerReason = 'manual') {
    try {
        if (!fs.existsSync(BACKUP_DIR)) {
            fs.mkdirSync(BACKUP_DIR, { recursive: true });
        }
        if (!fs.existsSync(DB_PATH)) return null;
        const timestamp = new Date().toISOString().replace(/[:.]/g, '-');
        const filename = `database_snapshot_${triggerReason}_${timestamp}.json`;
        const destPath = path.join(BACKUP_DIR, filename);
        fs.copyFileSync(DB_PATH, destPath);
        pruneRegulatoryBackups();
        return destPath;
    } catch (err) {
        console.error('[REGULATORY BACKUP ERROR]', err.message);
        return null;
    }
}

function deepMerge(target, source) {
    if (!source || typeof source !== 'object' || Array.isArray(source)) {
        return source !== undefined ? source : target;
    }
    const result = { ...(target || {}) };
    for (const key of Object.keys(source)) {
        if (source[key] !== null && typeof source[key] === 'object' && !Array.isArray(source[key])) {
            result[key] = deepMerge(result[key] || {}, source[key]);
        } else if (source[key] !== undefined) {
            result[key] = source[key];
        }
    }
    return result;
}

module.exports = {
    ROOT_DIR,
    DB_PATH,
    MODELS_DB_PATH,
    BACKUP_DIR,
    MAX_REGULATORY_BACKUPS,
    DEFAULT_SETTINGS,
    DEFAULT_SERVER_CONFIG,
    DEFAULT_SCHEMA,
    readDB,
    writeDB,
    getDatabase: readDB,
    saveDB: writeDB,
    APP_ENV,
    IS_DEV_WORKSPACE,
    LEASE_DEFAULTS,
    validateSettings,
    purgeOldLogs,
    createDatabaseBackup,
    pruneRegulatoryBackups,
    deepMerge,
    getNativePort,
    getTunnelConfig,
    getAppVersion,
    deleteWorkstationCascade
};
