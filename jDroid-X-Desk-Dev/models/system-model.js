/**
 * jDroid-X-Desk | Modular SystemModel (models/system-model.js)
 * OOPS MVC Model Layer: Local Desk Identity, Passcode, and Telemetry State.
 */
(function (global) {
    'use strict';

    // SSOT Consolidation: Proxy to LocalSystemModel (models/frontend-models.js) when loaded
    if (global.LocalSystemModel) {
        global.SystemModel = global.LocalSystemModel;
        return;
    }

    class SystemModel {
        constructor() {
            this.deviceId = 'JDX-INIT-0000';
            this.oneTimePass = 'k9X#m2P8';
            this.activeSession = null;
            this.telemetry = {
                downloadMBs: 0,
                uploadMBs: 0,
                pingMs: 0,
                fps: 0,
                lastAlarmTime: 0
            };
        }
    }

    global.SystemModel = SystemModel;
    global.LocalSystemModel = SystemModel;
})(typeof window !== 'undefined' ? window : globalThis);
