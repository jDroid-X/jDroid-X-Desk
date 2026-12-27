/**
 * jDroid-X-Desk | Unified Process Supervisor Service
 * Architecture: OOPS MVC Service Layer (Single Source of Truth)
 * Eliminates duplicate watchdogs and visible cmd.exe popups by enforcing
 * non-blocking tasklist probes and windowsHide: true across all child spawns.
 */
const fs = require('fs');
const path = require('path');
const { execFile, spawn } = require('child_process');

class ProcessSupervisor {
    constructor(rootDir, dbContext, bridgeDir = null) {
        this.rootDir = rootDir;
        this.bridgeDir = bridgeDir || rootDir;
        this.dbContext = dbContext;
        this._busy = false;
    }

    spawnSilentBinary(binPath, args = []) {
        if (!fs.existsSync(binPath)) return false;
        try {
            const child = spawn(binPath, args, {
                cwd: this.rootDir,
                detached: true,
                stdio: 'ignore',
                windowsHide: true
            });
            child.on('error', () => {});
            child.unref();
            return true;
        } catch (_) {
            return false;
        }
    }

    ensureCloudflared(tasklistLower = '', options = {}) {
        // Single-service governance: run-services.ps1 (OS mutex) owns cloudflared.exe lifecycle.
        // Only allow Node supervisor fallback when explicitly opted in or manually triggered via API.
        if (!(options && options.force === true) && process.env.BRIDGE_SUPERVISE_TUNNEL !== '1') return false;
        if (tasklistLower.includes('cloudflared.exe')) return false;
        const db = (this.dbContext && this.dbContext.readDB) ? this.dbContext.readDB() : {};
        const tunnelCfg = (this.dbContext && this.dbContext.getTunnelConfig)
            ? this.dbContext.getTunnelConfig(db)
            : { tunnelId: 'ad79a58a-f017-49a0-a560-7f654565a482', tunnelPort: 7700 };

        if (!tunnelCfg.tunnelId || !String(tunnelCfg.tunnelId).trim()) return false;
        const cfBin = fs.existsSync(path.join(this.bridgeDir, 'cloudflared.exe'))
            ? path.join(this.bridgeDir, 'cloudflared.exe')
            : path.join(this.rootDir, 'cloudflared.exe');
        const cfgPath = path.join(process.env.USERPROFILE || '', '.cloudflared', 'config.yml');
        if (fs.existsSync(cfBin) && fs.existsSync(cfgPath)) {
            return this.spawnSilentBinary(cfBin, ['--config', cfgPath, 'tunnel', 'run', tunnelCfg.tunnelId]);
        }
        return false;
    }

    ensureNativeCompanion(tasklistLower = '') {
        if (tasklistLower.includes('jdroid-x-desk.exe')) return false;
        // Skip spawning only while a fresh (<10m) EXE build/update replacement is actively in progress
        const updatePath = path.join(this.rootDir, 'jDroid-X-Desk.exe.update');
        const exePath = path.join(this.rootDir, 'jDroid-X-Desk.exe');
        if (fs.existsSync(updatePath)) {
            try {
                const uStat = fs.statSync(updatePath);
                const ageMs = Date.now() - uStat.mtimeMs;
                const exeNewer = fs.existsSync(exePath) && fs.statSync(exePath).mtimeMs >= uStat.mtimeMs;
                if (!exeNewer && ageMs < 10 * 60 * 1000) return false;
            } catch (_) {
                return false;
            }
        }
        return this.spawnSilentBinary(exePath, ['--tray']);
    }

    reconcileAll(callback, options = {}) {
        if (this._busy) {
            if (typeof callback === 'function') callback(null, []);
            return;
        }
        this._busy = true;
        execFile('tasklist', ['/NH'], { windowsHide: true }, (err, stdout) => {
            this._busy = false;
            if (err || !stdout) {
                if (typeof callback === 'function') callback(err || new Error('tasklist unavailable'), []);
                return;
            }
            const lower = stdout.toLowerCase();
            const actions = [];
            if (this.ensureCloudflared(lower)) {
                actions.push('Started Cloudflare Tunnel silently (windowsHide)');
            }
            // Only supervise jDroid-X-Desk.exe when explicitly requested; never hijack startup mutex or spawn headless ghost on 15s tick
            if (options && options.includeCompanion === true && this.ensureNativeCompanion(lower)) {
                const db = (this.dbContext && this.dbContext.readDB) ? this.dbContext.readDB() : {};
                const port = (this.dbContext && this.dbContext.getNativePort) ? this.dbContext.getNativePort(db) : 8088;
                actions.push(`Launched jDroid-X-Desk native tray service (Port ${port})`);
            }
            if (typeof callback === 'function') callback(null, actions);
        });
    }
}

module.exports = { ProcessSupervisor };
