/**
 * jDroid-X-Desk | Modular Auth & Invites Sub-Router
 * OOPS MVC Controller Sub-Router for /api/auth/* and /api/invites/*
 */
function registerAuthInvitesRoutes(app, deps) {
    const { readDB, writeDB, signalingService } = deps;

    app.get('/api/auth/status', (req, res) => {
        const db = readDB();
        const access = (db.settings && db.settings.access) || {};
        res.json({
            success: true,
            unattendedAccess: Boolean(access.unattendedAccess),
            requirePasscode: access.requirePasscode !== false
        });
    });

    app.get('/api/invites/summary', (req, res) => {
        const db = readDB();
        const invites = Array.isArray(db.invites) ? db.invites : [];
        const now = Date.now();
        const activePending = invites.filter(i => i.status === 'PENDING' && (!i.expiresAt || now <= i.expiresAt));
        res.json({
            success: true,
            total: invites.length,
            pendingCount: activePending.length,
            signalingProposals: signalingService ? signalingService.activeProposals.size : 0
        });
    });
}

module.exports = { registerAuthInvitesRoutes };
