/**
 * jDroid-X-Desk | Modular Relay & Stream Sub-Router
 * OOPS MVC Controller Sub-Router for relay diagnostics & stream capability checks.
 */
function registerRelayStreamRoutes(app, deps) {
    const { readDB, signalingService } = deps;

    app.get('/api/relay/capabilities', (req, res) => {
        const db = readDB();
        const conn = (db.settings && db.settings.connection) || {};
        res.json({
            success: true,
            protocols: ['DIRECT_P2P_UDP', 'CLOUD_RELAY_HTTPS', 'JDXD_BINARY_60FPS'],
            p2pPortRange: conn.p2pPortRange || '50001-50003',
            stunServers: conn.stunServers || [],
            activeSessions: signalingService ? signalingService.activeSessions.size : 0
        });
    });
}

module.exports = { registerRelayStreamRoutes };
