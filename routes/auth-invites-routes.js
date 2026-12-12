/**
 * jDroid-X-Desk | Modular Auth & Invites Sub-Router
 * OOPS MVC Controller Sub-Router for /api/auth/* and /api/invites/*
 */
function registerAuthInvitesRoutes(app, deps) {
    const { readDB, writeDB, signalingService, securityGuard } = deps;

    app.get('/api/auth/status', (req, res) => {
        const db = readDB();
        const access = (db.settings && db.settings.access) || {};
        res.json({
            success: true,
            unattendedAccess: Boolean(access.unattendedAccess),
            requirePasscode: access.requirePasscode !== false
        });
    });

    app.post('/api/security/lease/renew', (req, res) => {
        if (!securityGuard) return res.status(503).json({ success: false, error: 'SecurityGuard unavailable.' });
        const token = securityGuard.extractTokenFromRequest(req);
        const db = readDB();
        const result = securityGuard.renewLease(token, db);
        if (!result.valid) {
            return res.status(401).json({ success: false, error: result.error });
        }
        return res.json({ success: true, expiresAt: result.expiresAt, ttlMs: result.ttlMs, targetId: result.targetId });
    });

    app.post('/api/security/lease/revoke', (req, res) => {
        if (!securityGuard) return res.status(503).json({ success: false, error: 'SecurityGuard unavailable.' });
        const token = securityGuard.extractTokenFromRequest(req);
        const targetId = req.body && req.body.targetId;
        const sessionId = req.body && req.body.sessionId;
        let revoked = false;
        if (token) revoked = securityGuard.revokeLease(token) || revoked;
        if (targetId || sessionId) {
            revoked = (securityGuard.revokeByTargetOrSession(targetId, sessionId) > 0) || revoked;
        }
        return res.json({ success: true, revoked });
    });

    app.get('/api/security/lease/status', (req, res) => {
        if (!securityGuard) return res.status(503).json({ success: false, error: 'SecurityGuard unavailable.' });
        const token = securityGuard.extractTokenFromRequest(req);
        const targetId = req.query && req.query.targetId;
        const check = securityGuard.validateLease(token, targetId);
        if (!check.valid) {
            return res.status(401).json({ success: false, valid: false, reason: check.reason });
        }
        return res.json({
            success: true,
            valid: true,
            targetId: check.lease.targetId,
            sessionId: check.lease.sessionId,
            expiresAt: check.lease.expiresAt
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
