/**
 * jDroid-X-DeskBridge — Reusable 24/7 Cloudflare Edge Signaling Client
 * Option A SSOT: Connects DeskBridge (Dev/Prd) to jdroid-x-desk-bridge-{dev,prd}
 * Contract: /api/bridge/{status,config,register,heartbeat,nodes,ws}
 * Zero external dependencies (Node built-in crypto + global fetch).
 */

const crypto = require('crypto');

const DEFAULT_DEV_EDGE_URL = 'https://desk-dev.jdroid-x.com';
const DEFAULT_PRD_EDGE_URL = 'https://desk.jdroid-x.com';
const DEFAULT_IDLE_HEARTBEAT_SEC = 60;
const DEFAULT_ACTIVE_HEARTBEAT_SEC = 15;
const DEFAULT_USER_AGENT = 'jDroid-X-DeskBridge-Client/1.0';

function resolveEdgeBaseUrl({ appEnv, customUrl } = {}) {
    if (customUrl && String(customUrl).trim()) {
        return String(customUrl).trim().replace(/\/+$/, '');
    }
    const envName = String(appEnv || process.env.APP_ENV || 'development').trim().toLowerCase();
    return (envName === 'production' || envName === 'prd')
        ? DEFAULT_PRD_EDGE_URL
        : DEFAULT_DEV_EDGE_URL;
}

class EdgeBridgeClient {
    constructor(options = {}) {
        this.appEnv = String(options.appEnv || process.env.APP_ENV || 'development').trim().toLowerCase();
        this.baseUrl = resolveEdgeBaseUrl({
            appEnv: this.appEnv,
            customUrl: options.baseUrl || process.env.BRIDGE_EDGE_URL
        });
        this.bearerToken = String(options.bearerToken ?? process.env.BRIDGE_AUTH_TOKEN ?? '').trim();
        this.hmacSecret = String(options.hmacSecret ?? process.env.HMAC_SECRET ?? '').trim();
        this.userAgent = String(options.userAgent || process.env.BRIDGE_USER_AGENT || DEFAULT_USER_AGENT);
        this.idleHeartbeatSec = Number(options.idleHeartbeatSec || DEFAULT_IDLE_HEARTBEAT_SEC);
        this.activeHeartbeatSec = Number(options.activeHeartbeatSec || DEFAULT_ACTIVE_HEARTBEAT_SEC);
        this.timeoutMs = Number(options.timeoutMs || 10000);
        this.fetchImpl = options.fetchImpl || global.fetch;
        this.serverTimeOffsetMs = 0;
        this._timer = null;
    }

    nowMs() {
        return Date.now() + this.serverTimeOffsetMs;
    }

    syncServerTime(headerValue) {
        if (!headerValue) return this.serverTimeOffsetMs;
        const parsed = Date.parse(headerValue);
        if (Number.isFinite(parsed)) {
            this.serverTimeOffsetMs = parsed - Date.now();
        }
        return this.serverTimeOffsetMs;
    }

    buildSignedHeaders(rawBody = '', timestampMs = null) {
        const headers = {
            'Content-Type': 'application/json',
            'User-Agent': this.userAgent
        };
        if (this.bearerToken) {
            headers['Authorization'] = `Bearer ${this.bearerToken}`;
        }
        if (this.hmacSecret) {
            const ts = Math.trunc(timestampMs === null ? this.nowMs() : timestampMs);
            const sig = crypto
                .createHmac('sha256', this.hmacSecret)
                .update(`${ts}.${rawBody}`)
                .digest('hex');
            headers['X-Bridge-Timestamp'] = String(ts);
            headers['X-Bridge-Signature'] = sig;
        }
        return headers;
    }

    getWsUrl(deskId = '') {
        const wsBase = this.baseUrl.replace(/^https:/i, 'wss:').replace(/^http:/i, 'ws:');
        const q = deskId ? `?deskId=${encodeURIComponent(deskId)}` : '';
        return `${wsBase}/api/bridge/ws${q}`;
    }

    async _request(method, routePath, payload = null, { signed = false } = {}) {
        const url = `${this.baseUrl}${routePath}`;
        const rawBody = payload !== null ? JSON.stringify(payload) : '';
        const headers = signed
            ? this.buildSignedHeaders(rawBody)
            : { 'Content-Type': 'application/json', 'User-Agent': this.userAgent };

        const controller = new AbortController();
        const timer = setTimeout(() => controller.abort(), this.timeoutMs);
        try {
            const res = await this.fetchImpl(url, {
                method,
                headers,
                body: method === 'GET' ? undefined : rawBody,
                signal: controller.signal
            });
            const serverTimeHeader = res.headers && typeof res.headers.get === 'function'
                ? res.headers.get('X-Server-Time')
                : null;
            this.syncServerTime(serverTimeHeader);
            const text = await res.text();
            let data = null;
            try { data = text ? JSON.parse(text) : null; } catch { data = { raw: text }; }
            return { ok: res.ok, status: res.status, data, serverTimeOffsetMs: this.serverTimeOffsetMs };
        } catch (err) {
            return { ok: false, status: 0, error: err && err.message ? err.message : String(err) };
        } finally {
            clearTimeout(timer);
        }
    }

    getStatus() {
        return this._request('GET', '/api/bridge/status');
    }

    getConfig() {
        return this._request('GET', '/api/bridge/config');
    }

    getNodes() {
        return this._request('GET', '/api/bridge/nodes');
    }

    register(nodeInfo = {}) {
        return this._request('POST', '/api/bridge/register', {
            env: this.appEnv,
            provider: nodeInfo.provider || 'native_p2p_tunnel',
            ...nodeInfo
        }, { signed: true });
    }

    heartbeat(nodeInfo = {}) {
        return this._request('POST', '/api/bridge/heartbeat', {
            env: this.appEnv,
            ts: this.nowMs(),
            ...nodeInfo
        }, { signed: true });
    }

    wake(wakeInfo = {}) {
        return this._request('POST', '/api/bridge/wake', {
            env: this.appEnv,
            requestedAt: this.nowMs(),
            ...wakeInfo
        }, { signed: true });
    }

    sleep(sleepInfo = {}) {
        return this._request('POST', '/api/bridge/sleep', {
            env: this.appEnv,
            force: Boolean(sleepInfo.force),
            ...sleepInfo
        }, { signed: true });
    }

    startHeartbeat(nodeInfoFn, { active = false } = {}) {
        this.stopHeartbeat();
        const intervalMs = Math.max(5, active ? this.activeHeartbeatSec : this.idleHeartbeatSec) * 1000;
        const tick = () => {
            const info = typeof nodeInfoFn === 'function' ? nodeInfoFn() : (nodeInfoFn || {});
            this.heartbeat(info).catch(() => {});
        };
        tick();
        this._timer = setInterval(tick, intervalMs);
        if (typeof this._timer.unref === 'function') this._timer.unref();
        return this._timer;
    }

    stopHeartbeat() {
        if (this._timer) {
            clearInterval(this._timer);
            this._timer = null;
        }
    }
}

module.exports = {
    EdgeBridgeClient,
    resolveEdgeBaseUrl,
    DEFAULT_DEV_EDGE_URL,
    DEFAULT_PRD_EDGE_URL,
    DEFAULT_IDLE_HEARTBEAT_SEC,
    DEFAULT_ACTIVE_HEARTBEAT_SEC,
    DEFAULT_USER_AGENT
};
