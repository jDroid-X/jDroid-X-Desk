/**
 * jDroid-X-Desk | Modular System Health Sub-Router
 * OOPS MVC Controller Sub-Router for /api/health/summary and tunnel diagnostics.
 */
const fs = require('fs');
const path = require('path');

function resolveRegistryPath() {
    const deskPath = path.join(__dirname, '..', '..', 'config', 'tier-features-registry.json');
    if (fs.existsSync(deskPath)) return deskPath;
    const bridgePath = path.join(__dirname, '..', 'config', 'tier-features-registry.json');
    if (fs.existsSync(bridgePath)) return bridgePath;
    const localAppData = process.env.LOCALAPPDATA || '';
    if (localAppData) {
        const prodPath = path.join(localAppData, 'jDroid-X-Desk', 'config', 'tier-features-registry.json');
        if (fs.existsSync(prodPath)) return prodPath;
    }
    return deskPath;
}

function registerSystemHealthRoutes(app, deps) {
    const { readDB, getNativePort, getTunnelConfig } = deps;

    app.get('/api/health/summary', (req, res) => {
        const db = readDB();
        const nativePort = getNativePort(db);
        const tunnel = getTunnelConfig(db);
        res.json({
            success: true,
            status: 'OK',
            gatewayPort: process.env.PORT || tunnel.tunnelPort || 7700,
            nativePort,
            customDomain: tunnel.customDomain,
            uptimeSeconds: Math.round(process.uptime())
        });
    });

    app.get('/api/system/tier-features', (req, res) => {
        try {
            const registryPath = resolveRegistryPath();
            const raw = fs.readFileSync(registryPath, 'utf8');
            const data = JSON.parse(raw);
            const features = Array.isArray(data.features) ? data.features : [];
            const summary = {
                total: features.length,
                webCount: features.filter(f => f.web).length,
                miniCount: features.filter(f => f.mini).length,
                deskCount: features.filter(f => f.desk).length,
                allThreeCount: features.filter(f => f.web && f.mini && f.desk).length,
                twoTiersCount: features.filter(f => [f.web, f.mini, f.desk].filter(Boolean).length === 2).length,
                deskOnlyCount: features.filter(f => !f.web && !f.mini && f.desk).length
            };
            res.json({ success: true, ...data, summary });
        } catch (err) {
            res.status(500).json({ success: false, error: err.message });
        }
    });

    app.put('/api/system/tier-features', (req, res) => {
        try {
            const registryPath = resolveRegistryPath();
            const current = JSON.parse(fs.readFileSync(registryPath, 'utf8'));
            const incoming = req.body && Array.isArray(req.body.features) ? req.body.features : null;
            if (!incoming) {
                return res.status(400).json({ success: false, error: 'features array is required.' });
            }
            const byName = new Map(incoming.map(item => [String(item.name || ''), item]));
            current.features = (current.features || []).map(f => {
                const patch = byName.get(String(f.name || ''));
                if (!patch) return f;
                let w = typeof patch.web === 'boolean' ? patch.web : !!f.web;
                let m = typeof patch.mini === 'boolean' ? patch.mini : !!f.mini;
                let d = typeof patch.desk === 'boolean' ? patch.desk : !!f.desk;
                // Enforce strict subset cascade: Web ⊂ Mini ⊂ Desk
                if (patch.desk === false && f.desk !== false) { m = false; w = false; }
                else if (patch.mini === false && f.mini !== false) { w = false; }
                if (w) { m = true; d = true; }
                else if (m) { d = true; }
                return { ...f, web: w, mini: m, desk: d };
            });
            const tmpPath = registryPath + '.tmp';
            fs.writeFileSync(tmpPath, JSON.stringify(current, null, 2) + '\n', 'utf8');
            fs.renameSync(tmpPath, registryPath);
            const features = current.features;
            const summary = {
                total: features.length,
                webCount: features.filter(f => f.web).length,
                miniCount: features.filter(f => f.mini).length,
                deskCount: features.filter(f => f.desk).length,
                allThreeCount: features.filter(f => f.web && f.mini && f.desk).length,
                twoTiersCount: features.filter(f => [f.web, f.mini, f.desk].filter(Boolean).length === 2).length,
                deskOnlyCount: features.filter(f => !f.web && !f.mini && f.desk).length
            };
            res.json({ success: true, ...current, summary });
        } catch (err) {
            res.status(500).json({ success: false, error: err.message });
        }
    });
}

module.exports = { registerSystemHealthRoutes };
