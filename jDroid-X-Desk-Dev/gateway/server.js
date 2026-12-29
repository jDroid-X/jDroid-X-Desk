/**
 * jDroid-X-Desk Server Entrypoint (server.js)
 * Architecture: Clean OOPS MVC Gateway Entrypoint
 * Model Layer: models/db-context.js
 * Controller Layer: controllers/server-controller.js
 * Service Layer: services/hardware-monitor-service.js
 * Views Layer: views/ (index.html, admin.html)
 */

const express = require('express');
const path = require('path');
const fs = require('fs');
const { exec } = require('child_process');
const BRIDGE_ROOT = __dirname;
const DESK_ROOT = path.resolve(__dirname, '..');

function loadBridgeEnvFile() {
    const candidates = [
        process.env.LOCALAPPDATA ? path.join(process.env.LOCALAPPDATA, 'jDroid-X-Desk', 'bridge.env') : '',
        path.join(BRIDGE_ROOT, '.env'),
        path.join(DESK_ROOT, '.env')
    ].filter(Boolean);
    for (const filePath of candidates) {
        try {
            if (!fs.existsSync(filePath)) continue;
            const lines = fs.readFileSync(filePath, 'utf8').split(/\r?\n/);
            for (const rawLine of lines) {
                const line = rawLine.trim();
                if (!line || line.startsWith('#')) continue;
                const eqIdx = line.indexOf('=');
                if (eqIdx <= 0) continue;
                const key = line.slice(0, eqIdx).trim();
                let val = line.slice(eqIdx + 1).trim();
                if ((val.startsWith('"') && val.endsWith('"')) || (val.startsWith("'") && val.endsWith("'"))) {
                    val = val.slice(1, -1);
                }
                if (key && !process.env[key]) {
                    process.env[key] = val;
                }
            }
        } catch (_) {}
    }
}
loadBridgeEnvFile();

const dbContext = require('../models/db-context');
const { ProcessSupervisor } = require('./services/process-supervisor');
const { EdgeBridgeClient } = require('./services/edge-bridge-client');
const processSupervisor = new ProcessSupervisor(DESK_ROOT, dbContext, BRIDGE_ROOT);
const edgeBridgeClient = new EdgeBridgeClient();
const ServerController = require('./controllers/server-controller');

const app = express();
// Priority: environment variable > Cloudflare Tunnel Ingress Port 7700 > Gateway Fallbacks
const PORT = process.env.PORT || 7700;
const FALLBACK_PORT = 12345;

const EXIT_AUDIT_LOG = path.join(__dirname, 'exit_audit.log');
function appendAuditAsync(line) {
    try { fs.appendFile(EXIT_AUDIT_LOG, line, () => {}); } catch (_) {}
}

process.on('uncaughtException', (err) => {
    appendAuditAsync(`[UNCAUGHT] ${err.stack || err}\n`);
    console.error('[SERVER ERROR] Uncaught Exception:', err.message);
});
process.on('unhandledRejection', (reason) => {
    appendAuditAsync(`[REJECTION] ${reason && reason.stack ? reason.stack : reason}\n`);
    console.error('[SERVER ERROR] Unhandled Rejection:', reason);
});
process.on('exit', (code) => {
    try { fs.appendFileSync(EXIT_AUDIT_LOG, `[PROCESS_EXIT] code=${code} at ${new Date().toISOString()}\n`); } catch (_) {}
});
process.on('beforeExit', (code) => {
    appendAuditAsync(`[BEFORE_EXIT] code=${code} at ${new Date().toISOString()}\n`);
});

app.use(express.json({ limit: '15mb' }));
app.use(express.raw({ type: ['image/jpeg', 'image/*', 'application/octet-stream'], limit: '15mb' }));

// GAP-11: Explicit static deny regex blocking DB, logs, identity, secrets, and server internals over HTTP/tunnel
const STATIC_DENY_REGEX = /\/(database\.json|local_desk_identity\.json|server\.js|package(-lock)?\.json|cloudflared\.exe|compile_native\.bat|\.git|\.env|\.agent|gateway\/|deskbridge\/|models\/db-context\.js|controllers\/server-controller\.js|routes\/|native\/|requirement\/|archive rough\/)|(\.(log|stale|bak|bat|vbs|cer|cs|py|md|yaml|config|env))$/i;
app.use((req, res, next) => {
    const cleanPath = decodeURIComponent(req.path || '');
    if (STATIC_DENY_REGEX.test(cleanPath) && !cleanPath.startsWith('/api/')) {
        return res.status(403).json({ success: false, error: 'Forbidden resource' });
    }
    // E-03: Settings-driven CSRF Origin guard for state-changing API calls
    // Reads db.settings.security.{allowLanOrigins, trustedLanOrigins} dynamically (zero hardcoded policy)
    if (req.method !== 'GET' && req.method !== 'HEAD' && req.method !== 'OPTIONS' && req.path.startsWith('/api/')) {
        const origin = req.headers.origin;
        if (origin) {
            let originHost = '';
            try { originHost = new URL(origin).host.toLowerCase(); } catch (_) {}
            const reqHost = String(req.headers['x-forwarded-host'] || req.headers.host || '').toLowerCase();
            const isSameHost = Boolean(originHost && reqHost && originHost === reqHost);
            const sec = (dbContext && typeof dbContext.readDB === 'function') ? (dbContext.readDB().settings?.security || {}) : {};
            const allowLan = sec.allowLanOrigins !== false;
            const customTokens = String(sec.trustedLanOrigins || '').split(',').map(s => s.trim().toLowerCase()).filter(Boolean);
            const matchesCustom = allowLan && customTokens.some(tok => originHost.includes(tok));
            const isLanOrLocal = allowLan && /^https?:\/\/(localhost|127\.0\.0\.1|\[::1\]|10\.\d{1,3}\.\d{1,3}\.\d{1,3}|192\.168\.\d{1,3}\.\d{1,3}|172\.(1[6-9]|2\d|3[0-1])\.\d{1,3}\.\d{1,3}|100\.(6[4-9]|[7-9]\d|1[01]\d|12[0-7])\.\d{1,3}\.\d{1,3}|[a-z0-9-]+\.local)(:\d+)?$/i.test(origin);
            const isTrustedDomain = /^https:\/\/([a-z0-9-]+\.)?jdroid-x\.com$/i.test(origin);
            if (!isSameHost && !isLanOrLocal && !matchesCustom && !isTrustedDomain) {
                return res.status(403).json({ success: false, error: 'Cross-origin request denied' });
            }
        }
    }
    res.setHeader('Cache-Control', 'no-cache, must-revalidate');
    next();
});

// Holistic Gateway Mounts (Port 7700 /jdroid-x-desk/...)
app.use('/jdroid-x-desk', express.static(DESK_ROOT, { dotfiles: 'ignore', index: false }));

// Canonical OOPS MVC Route Mapping (Single Source of Truth — Desk root files are canonical)
const CANONICAL_INDEX = path.join(DESK_ROOT, 'index.html');
const CANONICAL_ADMIN = path.join(DESK_ROOT, 'admin.html');
const CANONICAL_APP_JS = path.join(DESK_ROOT, 'app.js');
const CANONICAL_STYLES = path.join(DESK_ROOT, 'styles.css');

app.get(['/', '/index.html', '/views/index.html', '/jdroid-x-desk', '/jdroid-x-desk/', '/jdroid-x-desk/index.html', '/jdroid-x-desk/views/index.html'], (req, res) => res.sendFile(CANONICAL_INDEX));
app.get(['/admin', '/admin.html', '/views/admin.html', '/jdroid-x-desk/admin', '/jdroid-x-desk/admin.html', '/jdroid-x-desk/views/admin.html'], (req, res) => res.sendFile(CANONICAL_ADMIN));
app.get(['/app.js', '/controllers/app-controller.js', '/jdroid-x-desk/app.js', '/jdroid-x-desk/controllers/app-controller.js'], (req, res) => res.sendFile(CANONICAL_APP_JS));
app.get(['/styles.css', '/styles/styles.css', '/jdroid-x-desk/styles.css', '/jdroid-x-desk/styles/styles.css'], (req, res) => res.sendFile(CANONICAL_STYLES));

// Encapsulated Static Route Mounts (OOPS MVC View & Asset Standard — dotfiles ignored, deny regex enforced above)
app.use(express.static(DESK_ROOT, { dotfiles: 'ignore', index: false }));
app.use(['/assets', '/styles/assets', '/jdroid-x-desk/assets', '/views/assets'], express.static(path.join(DESK_ROOT, 'assets')));
app.use('/views', express.static(path.join(DESK_ROOT, 'views')));
app.use(['/controllers', '/jdroid-x-desk/controllers'], express.static(path.join(DESK_ROOT, 'controllers')));
app.use(['/models', '/jdroid-x-desk/models'], express.static(path.join(DESK_ROOT, 'models')));
app.use('/controllers', express.static(path.join(DESK_ROOT, 'controllers')));
app.use('/models', express.static(path.join(DESK_ROOT, 'models')));
app.use('/services', express.static(path.join(DESK_ROOT, 'services')));
app.use('/scripts', express.static(path.join(DESK_ROOT, 'scripts')));
app.use('/styles', express.static(path.join(DESK_ROOT, 'styles')));

// Gateway Health, Telemetry & Ping Endpoints (Stage 6 Verification)
app.get(['/api/health', '/health'], (req, res) => {
    res.status(200).json({
        success: true,
        status: 'UP',
        appSlug: 'jdroid-x-desk',
        gatewayUrl: `http://localhost:${PORT}/jdroid-x-desk/index.html#remote-console`,
        port: PORT,
        uptime: process.uptime(),
        timestamp: new Date().toISOString()
    });
});

// Master Ping & Wake-on-Ping Bridge for Desktop Client & Colab Relay Compatibility
app.get(['/ping', '/api/ping', '/api/relay/ping', '/wake', '/api/relay/wake'], (req, res) => {
    const mem = process.memoryUsage();
    const ramStr = `${(mem.heapUsed / (1024 * 1024)).toFixed(1)} / ${(mem.heapTotal / (1024 * 1024)).toFixed(1)} MB`;
    
    // Dynamic config resolution from dbContext
    let customDomain = 'https://desk.jdroid-x.com';
    let relayServer = 'https://desk.jdroid-x.com';
    let tunnelUrl = 'https://desk.jdroid-x.com';
    try {
        const db = dbContext.readDB();
        if (db && db.settings && db.settings.connection) {
            if (db.settings.connection.customDomain) customDomain = db.settings.connection.customDomain;
            if (db.settings.connection.relayServer) relayServer = db.settings.connection.relayServer;
            if (db.settings.connection.relayUrl) tunnelUrl = db.settings.connection.relayUrl;
        }
    } catch (err) {
        console.warn('[PING CONFIG WARN]', err.message);
    }

    res.status(200).json({
        success: true,
        status: 'UP',
        service: 'jDroid-X Central Ingress Gateway',
        organization: 'jDroid-X Studio Enterprise',
        public_url: customDomain,
        relay_server: relayServer,
        tunnel_url: tunnelUrl,
        port: Number(PORT),
        active_devices: 1,
        system_ram: ramStr,
        gpu_ram: 'Hardware Direct',
        disk: 'Standard NVMe',
        timestamp: new Date().toISOString(),
        message: `jDroid-X Gateway Port ${PORT} active and operational.`
    });
});

// 24/7 Option A Cloudflare Edge Bridge Status & Lifecycle Proxy (reuses EdgeBridgeClient; includes C-11 legacy alias)
let localAiOffloadState = { paused: false, reason: '', updatedAt: null };

app.get(['/api/bridge/status', '/api/relay/bridge/status'], async (req, res) => {
    const edgeStatus = await edgeBridgeClient.getStatus();
    const httpCode = edgeStatus.ok ? 200 : 502;
    res.status(httpCode).json({
        success: edgeStatus.ok,
        env: edgeBridgeClient.appEnv,
        edgeUrl: edgeBridgeClient.baseUrl,
        wsUrl: edgeBridgeClient.getWsUrl(),
        authConfigured: Boolean(edgeBridgeClient.bearerToken || edgeBridgeClient.hmacSecret),
        serverTimeOffsetMs: edgeBridgeClient.serverTimeOffsetMs,
        localAiOffload: localAiOffloadState,
        edge: edgeStatus.ok ? edgeStatus.data : { error: edgeStatus.error || `HTTP ${edgeStatus.status}` },
        timestamp: new Date().toISOString()
    });
});

app.post(['/api/bridge/wake', '/api/relay/bridge/wake'], async (req, res) => {
    const result = await edgeBridgeClient.wake({
        deskId: (req.body && req.body.deskId) ? String(req.body.deskId) : 'desk-web-portal',
        source: (req.body && req.body.source) ? String(req.body.source) : 'explicit_button'
    });
    res.status(result.ok ? 200 : (result.status || 502)).json({
        success: result.ok,
        edge: result.data || { error: result.error || `HTTP ${result.status}` }
    });
});

app.post(['/api/bridge/sleep', '/api/relay/bridge/sleep'], async (req, res) => {
    const result = await edgeBridgeClient.sleep({
        deskId: (req.body && req.body.deskId) ? String(req.body.deskId) : 'kaggle-worker',
        force: req.body ? Boolean(req.body.force) : true
    });
    res.status(result.ok ? 200 : (result.status || 502)).json({
        success: result.ok,
        edge: result.data || { error: result.error || `HTTP ${result.status}` }
    });
});

app.get(['/api/bridge/local-ai-state', '/api/relay/bridge/local-ai-state'], (req, res) => {
    res.json({ success: true, localAiOffload: localAiOffloadState });
});

app.post(['/api/bridge/local-ai-pause', '/api/relay/bridge/local-ai-pause'], (req, res) => {
    const paused = Boolean(req.body && req.body.paused);
    const reason = (req.body && req.body.reason) ? String(req.body.reason) : (paused ? 'kaggle_3min_handover' : 'manual_or_kaggle_inactive');
    localAiOffloadState = { paused, reason, updatedAt: new Date().toISOString() };
    if (paused && process.platform === 'win32') {
        // Pause/stop ONLY optional local AI offload processes; keep :8088, :7700, and cloudflared UP
        exec('powershell -NoProfile -NonInteractive -Command "Get-Process ollama,ollama_llama_server -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue"', () => {});
    }
    res.json({ success: true, localAiOffload: localAiOffloadState });
});

// End-to-End System Dependencies & Integration Diagnostics API
app.get(['/api/system/diagnostics', '/api/dependencies/status'], async (req, res) => {
    const net = require('net');
    const http = require('http');

    const probePort = (port, host = '127.0.0.1', timeoutMs = 800) => {
        return new Promise((resolve) => {
            const socket = new net.Socket();
            let resolved = false;
            socket.setTimeout(timeoutMs);
            socket.once('connect', () => {
                resolved = true;
                socket.destroy();
                resolve(true);
            });
            socket.once('timeout', () => {
                if (!resolved) { resolved = true; socket.destroy(); resolve(false); }
            });
            socket.once('error', () => {
                if (!resolved) { resolved = true; resolve(false); }
            });
            socket.connect(port, host);
        });
    };

    const db = (dbContext && dbContext.readDB) ? dbContext.readDB() : {};
    const generalSettings = (db.settings && db.settings.general) ? db.settings.general : {};
    const connectionSettings = (db.settings && db.settings.connection) ? db.settings.connection : {};
    const companionPort = connectionSettings.relayPort || generalSettings.nativeCompanionPort || 8088;

    const isRelay8088Up = await probePort(companionPort);
    const isPort7700Up = true; // Current process is responding on this port

    let cloudflareTunnelActive = false;
    let cloudflareProcessRunning = false;
    try {
        const { execSync } = require('child_process');
        const tasklist = execSync('tasklist /FI "IMAGENAME eq cloudflared.exe" 2>nul', { encoding: 'utf8' });
        cloudflareProcessRunning = tasklist.toLowerCase().includes('cloudflared.exe');
    } catch (_) {}

    const brokenIntegrations = [];
    if (!isRelay8088Up) {
        brokenIntegrations.push(`Desktop Embedded Relay (Port ${companionPort}) is not listening`);
    }
    if (!cloudflareProcessRunning) {
        brokenIntegrations.push('Cloudflare Tunnel Daemon (cloudflared.exe) is not running');
    }

    res.status(200).json({
        success: true,
        timestamp: new Date().toISOString(),
        gateway: {
            port: PORT,
            status: 'UP',
            uptimeSeconds: Math.floor(process.uptime()),
            gatewayUrl: `http://localhost:${PORT}/jdroid-x-desk/index.html#remote-console`
        },
        dependencies: {
            ingressPort7700: { active: isPort7700Up, status: 'LISTENING', port: PORT },
            desktopRelay8088: { active: isRelay8088Up, status: isRelay8088Up ? 'ONLINE' : 'OFFLINE', port: companionPort },
            cloudflareTunnel: {
                active: cloudflareProcessRunning,
                status: cloudflareProcessRunning ? 'ACTIVE' : 'DISCONNECTED',
                customDomain: (db && db.settings && db.settings.connection && db.settings.connection.customDomain) || 'https://desk.jdroid-x.com'
            },
            nodeRuntime: {
                version: process.version,
                executable: process.execPath,
                platform: process.platform,
                arch: process.arch
            }
        },
        brokenIntegrations: brokenIntegrations,
        allHealthy: brokenIntegrations.length === 0
    });
});

// Automated Self-Healing / Autostart Dispatcher (Unified ProcessSupervisor)
app.post(['/api/system/heal', '/api/dependencies/heal'], (req, res) => {
    const includeCompanion = Boolean(req.body && req.body.includeCompanion);
    processSupervisor.reconcileAll((err, healedActions) => {
        res.status(200).json({
            success: true,
            healed: true,
            actions: (healedActions && healedActions.length > 0) ? healedActions : ['All services are already active.'],
            timestamp: new Date().toISOString()
        });
    }, { includeCompanion });
});

app.get('/api/gateway/routes', (req, res) => {
    const routeFile = path.join(BRIDGE_ROOT, 'scripts', 'gateway_routes.json');
    if (fs.existsSync(routeFile)) {
        return res.sendFile(routeFile);
    }
    res.status(404).json({ success: false, error: 'Gateway routes registry not found.' });
});

app.get('/api/version', (req, res) => {
    const exeFile = path.join(DESK_ROOT, 'jDroid-X-Desk.exe');
    let exeSize = 0;
    if (fs.existsSync(exeFile)) {
        try { exeSize = fs.statSync(exeFile).size; } catch (_) {}
    }
    const db = (dbContext && dbContext.readDB) ? dbContext.readDB() : {};
    const generalSettings = (db.settings && db.settings.general) ? db.settings.general : {};
    const connectionSettings = (db.settings && db.settings.connection) ? db.settings.connection : {};
    const targetVersion = (dbContext && dbContext.getAppVersion) ? dbContext.getAppVersion(db) : (generalSettings.targetReleaseVersion || '0.0.0.0');
    const githubUrl = generalSettings.githubDownloadUrl || 'https://github.com/jDroid-X/jDroid-X-Desk/raw/main/jDroid-X-Desk.exe';
    const companionPort = connectionSettings.relayPort || generalSettings.nativeCompanionPort || 8088;

    res.status(200).json({
        success: true,
        name: 'jDroid-X-Desk',
        version: targetVersion,
        targetReleaseVersion: targetVersion,
        githubDownloadUrl: githubUrl,
        nativeCompanionPort: companionPort,
        author: 'jDroid-X',
        license: 'MIT',
        exeSize: exeSize,
        exeSizeKb: Math.round(exeSize / 1024),
        downloadUrl: '/api/download-exe',
        portalUrl: connectionSettings.portalUrl || generalSettings.portalUrl || 'https://www.jdroid-x.com',
        customDomain: connectionSettings.customDomain || 'https://desk.jdroid-x.com',
        timestamp: new Date().toISOString()
    });
});

let reqLogSeq = 1;

// Automatic Hourly Background 7-Day Log Purging & Process Supervisor Timers
// Started ONLY after primary PORT binds successfully so duplicate instances exit cleanly.
function startBackgroundWatchdogs() {
    setInterval(() => {
        try {
            const db = dbContext.readDB();
            if (dbContext.purgeOldLogs(db)) dbContext.writeDB(db);
        } catch (_) {}
    }, 3600000); // 1 Hour

    // Silent Cloudflare Tunnel & Headless Companion Watchdog (Every 15s, Single SSOT Supervisor)
    setInterval(() => {
        processSupervisor.reconcileAll();
    }, 15000);

    // Optional 24/7 Cloudflare Edge Heartbeat (active only when auth secrets are configured)
    if (process.env.ENABLE_EDGE_HEARTBEAT !== '0' && (edgeBridgeClient.bearerToken || edgeBridgeClient.hmacSecret)) {
        edgeBridgeClient.startHeartbeat(() => ({
            deskId: process.env.DESK_ID || 'desk-gateway',
            provider: 'native_p2p_tunnel',
            port: Number(PORT)
        }), { active: false });
    }
}

// IN/OUT Request Logger Middleware for API Endpoints
app.use((req, res, next) => {
    // Exclude static assets and high-frequency relay/heartbeat/health routes from synchronous DB disk writes
    if (
        req.url.match(/\.(html|css|js|png|jpg|ico|svg|vbs|bat|sh)$/i) ||
        req.url.startsWith('/api/relay/') ||
        req.url.startsWith('/api/bridge/') ||
        req.url.startsWith('/api/signaling/') ||
        req.url.startsWith('/api/logs') ||
        req.url === '/ping' ||
        req.url === '/api/health'
    ) {
        return next();
    }

    const start = Date.now();
    const clientIp = (req.headers['x-forwarded-for'] || req.socket.remoteAddress || '127.0.0.1').replace('::ffff:', '');

    res.on('finish', () => {
        const durationMs = Date.now() - start;
        if (req.url.startsWith('/api/logs')) return;

        try {
            const db = dbContext.readDB();
            const logEntry = {
                id: `REQ-${Date.now()}-${reqLogSeq++}`,
                level: res.statusCode >= 400 ? (res.statusCode >= 500 ? 'ERROR' : 'WARN') : 'INFO',
                stage: 'HTTP_TRAFFIC',
                method: req.method,
                url: req.url,
                ip: clientIp,
                statusCode: res.statusCode,
                rttMs: durationMs,
                msg: `[IN/OUT] ${req.method} ${req.url} -> HTTP ${res.statusCode} (${durationMs}ms) from ${clientIp}`,
                timestamp: new Date().toISOString()
            };

            db.logs.push(logEntry);
            dbContext.purgeOldLogs(db);
            dbContext.writeDB(db);
        } catch (_) {}
    });

    next();
});

// Register OOPS MVC Controller routes
ServerController.registerRoutes(app, dbContext);

// Primary Server Listener (Gateway Port 7700)
const server = app.listen(PORT, '0.0.0.0', () => {
    console.log(`[SUCCESS] jDroid-X-Desk Server running on http://localhost:${PORT}`);
    console.log(`[GATEWAY] Unified Gateway route mounted at http://localhost:${PORT}/jdroid-x-desk/index.html#remote-console`);
    startBackgroundWatchdogs();
});
ServerController.attachWebSocket(server);
server.on('error', (err) => {
    if (err.code === 'EADDRINUSE') {
        console.log(`[INFO] Port ${PORT} already in use. Exiting duplicate gateway instance cleanly.`);
        process.exit(0);
    } else {
        console.error('[SERVER ERROR]', err.message);
    }
});

// Optional Dual-Listener on Port 12345 (Chesterton's Fence: Backward Compatibility)
let legacyServer = null;
if (String(PORT) !== String(FALLBACK_PORT) && !process.env.NO_DUAL_PORT) {
    try {
        legacyServer = app.listen(FALLBACK_PORT, '0.0.0.0', () => {
            console.log(`[COMPAT] Backward-compatible legacy listener active on http://localhost:${FALLBACK_PORT}`);
        });
        ServerController.attachWebSocket(legacyServer);
        legacyServer.on('error', (err) => {
            if (err.code === 'EADDRINUSE') {
                console.log(`[INFO] Legacy port ${FALLBACK_PORT} already bound or in use by another instance.`);
            }
        });
    } catch (_) {}
}

// E-14: Graceful SIGINT/SIGTERM shutdown handler
function gracefulShutdown(signal) {
    console.log(`[SHUTDOWN] Received ${signal}, closing listeners cleanly...`);
    edgeBridgeClient.stopHeartbeat();
    appendAuditAsync(`[SHUTDOWN] signal=${signal} at ${new Date().toISOString()}\n`);
    try { server.close(() => process.exit(0)); } catch (_) { process.exit(0); }
    try { if (legacyServer) legacyServer.close(); } catch (_) {}
    setTimeout(() => process.exit(0), 3000).unref();
}
process.on('SIGINT', () => gracefulShutdown('SIGINT'));
process.on('SIGTERM', () => gracefulShutdown('SIGTERM'));

// Backward-compatible re-exports for legacy callers (Chesterton's Fence)
module.exports = {
    app,
    server,
    dbContext,
    ServerController,
    readDB: dbContext.readDB,
    writeDB: dbContext.writeDB,
    purgeOldLogs: dbContext.purgeOldLogs,
    deepMerge: dbContext.deepMerge,
    DEFAULT_SETTINGS: dbContext.DEFAULT_SETTINGS,
    DEFAULT_SERVER_CONFIG: dbContext.DEFAULT_SERVER_CONFIG,
    DEFAULT_SCHEMA: dbContext.DEFAULT_SCHEMA
};
