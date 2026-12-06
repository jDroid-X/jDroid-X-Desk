/**
 * jDroid-X-Desk | Modular SystemModel (models/system-model.js)
 * OOPS MVC Model Layer: Local Desk Identity, Passcode, and Telemetry State.
 */
(function (global) {
    'use strict';

    class SystemModel {
        constructor() {
            this.deviceId = 'JDX-INIT-0000';
            this.oneTimePass = 'k9X#m2P8';
            this.activeSession = null;
            this.telemetry = {
                downloadMBs: 2.45,
                uploadMBs: 0.82,
                pingMs: 14,
                fps: 60,
                lastAlarmTime: 0
            };
        }
    }

    global.SystemModel = SystemModel;
    if (!global.LocalSystemModel) global.LocalSystemModel = SystemModel;
})(typeof window !== 'undefined' ? window : globalThis);
