/**
 * jDroid-X-Desk | Modular 5-Stage Signaling Sub-Router
 * Extracted from controllers/server-controller.js for OOPS MVC modularity.
 */
function registerSignalingRoutes(app, signalingService, onTerminateTarget) {
    app.post('/api/signaling/propose', (req, res) => {
        const { sourceId, targetId, requestedAccess } = req.body || {};
        const result = signalingService.proposeSession(sourceId, targetId, requestedAccess);
        if (!result.success) {
            return res.status(400).json(result);
        }
        res.status(200).json(result);
    });

    app.get('/api/signaling/consent/:proposalId', (req, res) => {
        const proposal = signalingService.activeProposals.get(req.params.proposalId);
        if (!proposal) {
            return res.status(404).json({ success: false, error: 'Proposal not found or expired.' });
        }
        res.status(200).json({ success: true, proposal });
    });

    app.post('/api/signaling/consent', (req, res) => {
        const { proposalId, decision, permissions } = req.body || {};
        const result = signalingService.handleHostConsent(proposalId, decision, permissions);
        if (!result.success) {
            return res.status(400).json(result);
        }
        res.status(200).json(result);
    });

    app.post('/api/signaling/resolve-transport', (req, res) => {
        const { sessionId, transportType } = req.body || {};
        const result = signalingService.resolveTransportPath(sessionId, transportType);
        if (!result.success) {
            return res.status(400).json(result);
        }
        res.status(200).json(result);
    });

    app.get('/api/signaling/session/:sessionId', (req, res) => {
        const session = signalingService.activeSessions.get(req.params.sessionId);
        if (!session) {
            return res.status(404).json({ success: false, error: 'Session not found or already terminated.' });
        }
        res.status(200).json({ success: true, session });
    });

    app.post(['/api/signaling/terminate', '/api/relay/terminate'], (req, res) => {
        const { sessionId, reason } = req.body || {};
        const termResult = signalingService.terminateSession(sessionId, reason);
        if (termResult.success && termResult.session && termResult.session.targetId) {
            if (typeof onTerminateTarget === 'function') {
                onTerminateTarget(termResult.session.targetId);
            }
        }
        res.status(termResult.success ? 200 : 404).json({
            syntheticModifierRelease: true,
            ...termResult,
            status: termResult.success ? 'TERMINATED' : 'NOT_FOUND'
        });
    });
}

module.exports = { registerSignalingRoutes };
