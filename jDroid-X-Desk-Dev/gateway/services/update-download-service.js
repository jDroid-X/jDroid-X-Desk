/**
 * jDroid-X-Desk | Update & Download Service
 * Architecture: OOPS MVC Service/Model Layer
 * Single Source of Truth (SSOT) for version manifest, SHA-256 checksums,
 * and portable executable / client script resolution.
 */
const fs = require('fs');
const path = require('path');
const crypto = require('crypto');

const DEFAULT_GITHUB_DEV_BASE = 'https://raw.githubusercontent.com/jDroid-X/jDroid-X-Desk/main/jDroid-X-Desk-Dev';
const DEFAULT_GITHUB_EXE_URL = `${DEFAULT_GITHUB_DEV_BASE}/jDroid-X-Desk.exe`;

class UpdateDownloadService {
    constructor(options = {}) {
        this.rootDir = options.rootDir || path.join(__dirname, '..', '..');
        this.dbContext = options.dbContext || null;
        this._cachedExeHash = { mtimeMs: 0, size: 0, sha256: null };
    }

    /**
     * Resolve artifact path across Dev/Prd/Root layouts without duplicating path logic.
     */
    resolveArtifactPath(filename) {
        const candidates = [
            path.join(this.rootDir, filename),
            path.join(__dirname, '..', '..', filename)
        ];
        for (const p of candidates) {
            if (fs.existsSync(p)) return p;
        }
        return candidates[0];
    }

    /**
     * Read version.json manifest safely if present.
     */
    readVersionManifest() {
        const manifestPath = this.resolveArtifactPath('version.json');
        if (!fs.existsSync(manifestPath)) return {};
        try {
            return JSON.parse(fs.readFileSync(manifestPath, 'utf8').replace(/^\uFEFF/, ''));
        } catch (_) {
            return {};
        }
    }

    /**
     * Compute or return cached SHA-256 of jDroid-X-Desk.exe when file mtime/size matches.
     */
    getExeStatsAndHash(exePath) {
        if (!exePath || !fs.existsSync(exePath)) {
            return { exists: false, size: 0, sha256: null, buildTimeUtc: null };
        }
        try {
            const st = fs.statSync(exePath);
            if (this._cachedExeHash.mtimeMs === st.mtimeMs && this._cachedExeHash.size === st.size && this._cachedExeHash.sha256) {
                return {
                    exists: true,
                    size: st.size,
                    sha256: this._cachedExeHash.sha256,
                    buildTimeUtc: st.mtime.toISOString()
                };
            }
            const buf = fs.readFileSync(exePath);
            const sha256 = crypto.createHash('sha256').update(buf).digest('hex').toLowerCase();
            this._cachedExeHash = { mtimeMs: st.mtimeMs, size: st.size, sha256 };
            return {
                exists: true,
                size: st.size,
                sha256,
                buildTimeUtc: st.mtime.toISOString()
            };
        } catch (_) {
            return { exists: false, size: 0, sha256: null, buildTimeUtc: null };
        }
    }

    /**
     * Normalize legacy root GitHub URLs that became 404 after Dev/Prd split.
     */
    normalizeGithubExeUrl(rawUrl) {
        const candidate = (rawUrl || '').trim();
        if (!candidate) return DEFAULT_GITHUB_EXE_URL;
        if (candidate === 'https://github.com/jDroid-X/jDroid-X-Desk/raw/main/jDroid-X-Desk.exe' ||
            candidate === 'https://raw.githubusercontent.com/jDroid-X/jDroid-X-Desk/main/jDroid-X-Desk.exe') {
            return DEFAULT_GITHUB_EXE_URL;
        }
        return candidate;
    }

    /**
     * Build unified /api/version metadata payload compatible with both Web UI and Native AutoUpdateManager.
     */
    getVersionMetadata(reqHostBase = null) {
        const db = (this.dbContext && this.dbContext.readDB) ? this.dbContext.readDB() : {};
        const generalSettings = (db.settings && db.settings.general) ? db.settings.general : {};
        const connectionSettings = (db.settings && db.settings.connection) ? db.settings.connection : {};
        const manifest = this.readVersionManifest();

        const exePath = this.resolveArtifactPath('jDroid-X-Desk.exe');
        const exeStats = this.getExeStatsAndHash(exePath);
        const targetVersion = (this.dbContext && this.dbContext.getAppVersion)
            ? this.dbContext.getAppVersion(db)
            : (manifest.version || generalSettings.targetReleaseVersion || '0.0.0.0');

        const customDomain = (connectionSettings.customDomain || 'https://desk.jdroid-x.com').replace(/\/+$/, '');
        const githubUrl = this.normalizeGithubExeUrl(
            manifest.exeUrl || connectionSettings.githubDownloadUrl || generalSettings.githubDownloadUrl
        );
        const companionPort = connectionSettings.relayPort || generalSettings.nativeCompanionPort || 8088;
        const absoluteExeUrl = reqHostBase
            ? `${reqHostBase.replace(/\/+$/, '')}/api/download-exe`
            : `${customDomain}/api/download-exe`;

        return {
            success: true,
            name: 'jDroid-X-Desk',
            version: targetVersion,
            targetReleaseVersion: targetVersion,
            releaseDate: manifest.releaseDate || new Date().toISOString().slice(0, 10),
            description: manifest.description || `jDroid-X-Desk v${targetVersion}`,
            githubDownloadUrl: githubUrl,
            exeUrl: absoluteExeUrl,
            sha256: exeStats.sha256 || manifest.sha256 || null,
            nativeCompanionPort: companionPort,
            author: 'jDroid-X',
            license: 'MIT',
            exeSize: exeStats.size || manifest.exeSize || 0,
            exeSizeKb: Math.round((exeStats.size || manifest.exeSize || 0) / 1024),
            buildTimeUtc: exeStats.buildTimeUtc || null,
            downloadUrl: '/api/download-exe',
            portalUrl: connectionSettings.portalUrl || generalSettings.portalUrl || 'https://www.jdroid-x.com',
            customDomain,
            timestamp: new Date().toISOString()
        };
    }

    getExecutableDownloadInfo() {
        const exeFile = this.resolveArtifactPath('jDroid-X-Desk.exe');
        if (!fs.existsSync(exeFile)) return { exists: false, filePath: exeFile };
        const stats = this.getExeStatsAndHash(exeFile);
        return {
            exists: true,
            filePath: exeFile,
            filename: 'jDroid-X-Desk.exe',
            size: stats.size,
            sha256: stats.sha256
        };
    }

    getClientScriptDownloadInfo() {
        const clientFile = this.resolveArtifactPath('jDroid-X-Client.bat');
        return {
            exists: fs.existsSync(clientFile),
            filePath: clientFile,
            filename: 'jDroid-X-Client.bat'
        };
    }
}

module.exports = { UpdateDownloadService, DEFAULT_GITHUB_DEV_BASE, DEFAULT_GITHUB_EXE_URL };
