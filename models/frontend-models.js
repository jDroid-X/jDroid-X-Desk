/**
 * jDroid-X-Desk | Frontend OOPS MVC Models
 * Extracted from app.js for modular OOPS MVC separation of concerns.
 */
(function (global) {
    'use strict';

    class LocalSystemModel {
        constructor() {
            this.deviceId = 'JDX-INIT-0000';
            this.oneTimePass = 'k9X#m2P8';
            this.activeSession = null;

            // Jarvis Telemetry (MB/s & 4G Thresholds)
            this.telemetry = {
                downloadMBs: 2.45,
                uploadMBs: 0.82,
                pingMs: 14,
                fps: 60,
                lastAlarmTime: 0
            };
        }
    }

    class SystemSettingsModel {
        constructor() {
            this.startupEnabled = false;
            const storage = (typeof window !== 'undefined' && window.storageService) ? window.storageService : null;
            const getStore = (k, defVal) => {
                if (storage) return storage.get(k, defVal);
                try { const v = typeof localStorage !== 'undefined' ? localStorage.getItem('jdx_' + k) : null; return v !== null ? v : defVal; } catch (_) { return defVal; }
            };

            this.firebaseApiKey = getStore('fb_api_key', 'AIzaSyCUfP_cQmVghxDYfUiuPDUycTBAUU9VR-8');
            this.firebaseProjectId = getStore('fb_project_id', 'jfirebaselogin');
            this.firebaseDbUrl = getStore('fb_db_url', 'https://jfirebaselogin-default-rtdb.firebaseio.com');
            this.firebaseMessagingSenderId = getStore('fb_messaging_sender_id', '734511435834');
            this.firebaseAppId = getStore('fb_app_id', '1:734511435834:web:bcd459e356b15c0cfbe503');
            this.firebaseMeasurementId = getStore('fb_measurement_id', 'G-NTGPTX1H22');

            // 13-Screen Smart Grid Configurations (Unified via StorageService)
            this.dashAutoConnect = String(getStore('set_dash_auto', 'false')) === 'true';
            this.dashResolution = getStore('set_dash_res', '1080p');
            this.monVerbose = String(getStore('set_mon_verbose', 'false')) === 'true';
            this.monBuffer = parseInt(getStore('set_mon_buffer', '50'), 10);
            this.fleetAutoPing = String(getStore('set_fleet_ping', 'false')) === 'true';
            this.fleetTimeout = parseInt(getStore('set_fleet_timeout', '120'), 10);
            this.mapTheme = getStore('set_map_theme', 'Dark Vector');
            this.mapCluster = String(getStore('set_map_cluster', 'true')) !== 'false';
            this.histPurge = parseInt(getStore('set_hist_purge', '30'), 10);
            this.histAcc = parseInt(getStore('set_hist_acc', '50'), 10);
            this.grpSync = getStore('set_grp_sync', 'Real-time');
            this.zoneRadius = parseInt(getStore('set_zone_rad', '200'), 10);
            this.zoneSeverity = getStore('set_zone_sev', 'Critical (Alarm)');
            this.guardMfa = String(getStore('set_grd_mfa', 'true')) !== 'false';
            this.guardInherit = String(getStore('set_grd_inherit', 'false')) === 'true';
            this.notifSound = String(getStore('set_notif_sound', 'true')) !== 'false';
            this.toastDuration = parseInt(getStore('set_toast_duration', '4'), 10);
            this.healthBatt = parseInt(getStore('set_hlth_batt', '15'), 10);
            this.healthTemp = parseInt(getStore('set_hlth_temp', '80'), 10);
            this.profSync = String(getStore('set_prof_sync', 'true')) !== 'false';
            this.profIdle = parseInt(getStore('set_prof_idle', '30'), 10);
            this.privTelemetry = String(getStore('set_priv_telemetry', 'false')) === 'true';
            this.privBackup = String(getStore('set_priv_backup', 'true')) !== 'false';

            this.connType = '5G Direct P2P';
            this.ipAddress = '127.0.0.1';
            this.iceServers = [
                { urls: 'stun:stun.l.google.com:19302' },
                { urls: 'stun:stun1.l.google.com:19302' },
                { urls: 'stun:stun2.l.google.com:19302' },
                { urls: 'stun:stun3.l.google.com:19302' },
                { urls: 'stun:stun4.l.google.com:19302' },
                { urls: 'stun:stun.services.mozilla.com:3478' }
            ];
        }

        async fetchFromAPI() {
            const api = (typeof window !== 'undefined' && window.apiClient) ? window.apiClient : null;
            try {
                const data = api ? await api.get('/api/settings') : await fetch('/api/settings').then(r => r.json());
                if (data && data.success && data.data) {
                    Object.assign(this, data.data);
                    if (data.data.connection && Array.isArray(data.data.connection.stunServers)) {
                        this.iceServers = data.data.connection.stunServers.map(u => ({ urls: u.trim() }));
                    }
                    if (data.data.cloud && data.data.cloud.firebase) {
                        const fb = data.data.cloud.firebase;
                        if (fb.apiKey) this.firebaseApiKey = fb.apiKey;
                        if (fb.appId) this.firebaseAppId = fb.appId;
                        if (fb.projectId) this.firebaseProjectId = fb.projectId;
                        if (fb.dbUrl) this.firebaseDbUrl = fb.dbUrl;
                        if (fb.messagingSenderId) this.firebaseMessagingSenderId = fb.messagingSenderId;
                    }
                }
            } catch (e) { console.warn('Failed to fetch settings from API:', e); }

            try {
                const telemData = api ? await api.get('/api/system-telemetry') : await fetch('/api/system-telemetry').then(r => r.json());
                if (telemData && telemData.success && telemData.data && Array.isArray(telemData.data.interfaces) && telemData.data.interfaces[0]) {
                    this.ipAddress = telemData.data.interfaces[0].address || window.location.hostname || '127.0.0.1';
                }
            } catch (_) {}
        }

        async saveToAPI(updatedFields) {
            try {
                Object.assign(this, updatedFields);
                const api = (typeof window !== 'undefined' && window.apiClient) ? window.apiClient : null;
                if (api) {
                    await api.put('/api/settings', updatedFields);
                } else {
                    await fetch('/api/settings', {
                        method: 'PUT',
                        headers: { 'Content-Type': 'application/json' },
                        body: JSON.stringify(updatedFields)
                    });
                }
            } catch (e) { console.warn('Failed to save settings to API:', e); }
        }

        async savePermissionProfile(profile) {
            try {
                const api = (typeof window !== 'undefined' && window.apiClient) ? window.apiClient : null;
                if (api) return await api.post('/api/permission-profiles', profile);
                const res = await fetch('/api/permission-profiles', {
                    method: 'POST',
                    headers: { 'Content-Type': 'application/json' },
                    body: JSON.stringify(profile)
                });
                return await res.json();
            } catch (e) {
                console.warn('Failed to save permission profile:', e);
                return { success: false, error: e.message };
            }
        }

        getFleetBatchLimit() {
            return (this.fleet && typeof this.fleet.batchLimit === 'number') ? this.fleet.batchLimit : 8;
        }

        getHistoryBatchLimit() {
            return (this.history && typeof this.history.batchLimit === 'number') ? this.history.batchLimit : 10;
        }

        getOtpPrefix() {
            return (this.security && this.security.otpPrefix) ? this.security.otpPrefix : 'JDX-';
        }
    }

    global.LocalSystemModel = LocalSystemModel;
    global.SystemSettingsModel = SystemSettingsModel;
})(typeof window !== 'undefined' ? window : globalThis);
