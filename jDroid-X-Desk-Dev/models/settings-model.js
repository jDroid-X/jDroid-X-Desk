/**
 * jDroid-X-Desk | Modular SettingsModel (models/settings-model.js)
 * OOPS MVC Model Layer: Application Settings, Cloud Config, and HITL Permissions.
 */
(function (global) {
    'use strict';

    // SSOT Consolidation: Proxy to SystemSettingsModel superset (models/frontend-models.js) when loaded
    // Preserves fetchFromAPI(), saveToAPI(), savePermissionProfile(), batch limits, and unified iceServers.
    if (global.SystemSettingsModel) {
        global.SettingsModel = global.SystemSettingsModel;
        return;
    }

    class SettingsModel {
        constructor() {
            this.startupEnabled = false;
            this.connType = '5G Direct P2P';
            this.ipAddress = '127.0.0.1';
            this.iceServers = [
                { urls: 'stun:stun.l.google.com:19302' },
                { urls: 'stun:stun1.l.google.com:19302' },
                { urls: 'stun:stun.cloudflare.com:3478' }
            ];
            this.ui = {
                portalBreakpointPx: 760,
                containerMinWidthPx: 340,
                containerMaxWidthPx: 1400
            };
            this.input = {
                hostOverrideCooldownMs: 1500
            };
        }

        async load() {
            const api = (typeof window !== 'undefined' && window.apiClient) ? window.apiClient : null;
            if (!api) return null;
            const res = await api.get('/api/settings');
            if (res && res.success && res.data) Object.assign(this, res.data);
            return this;
        }

        async save(updatedFields) {
            Object.assign(this, updatedFields);
            const api = (typeof window !== 'undefined' && window.apiClient) ? window.apiClient : null;
            return api ? api.put('/api/settings', updatedFields) : null;
        }
    }

    global.SettingsModel = SettingsModel;
})(typeof window !== 'undefined' ? window : globalThis);
