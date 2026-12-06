/**
 * jDroid-X-Desk | Modular System Health Sub-Router
 * OOPS MVC Controller Sub-Router for /api/health/summary and tunnel diagnostics.
 */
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
}

module.exports = { registerSystemHealthRoutes };
