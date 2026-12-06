/**
 * jDroid-X-Desk | Modular SessionController (controllers/session-controller.js)
 * OOPS MVC Controller Layer: Manages Signaling Proposals, Consent, and Teardown.
 */
(function (global) {
    'use strict';

    class ModularSessionController {
        async propose(sourceId, targetId, requestedAccess = 'FULL_CONTROL') {
            const api = (typeof window !== 'undefined' && window.apiClient) ? window.apiClient : null;
            return api ? api.post('/api/signaling/propose', { sourceId, targetId, requestedAccess }) : null;
        }

        async terminate(sessionId, reason = 'User requested disconnect') {
            const api = (typeof window !== 'undefined' && window.apiClient) ? window.apiClient : null;
            return api ? api.post('/api/signaling/terminate', { sessionId, reason }) : null;
        }
    }

    global.ModularSessionController = ModularSessionController;
})(typeof window !== 'undefined' ? window : globalThis);
