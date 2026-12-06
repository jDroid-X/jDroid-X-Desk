/**
 * jDroid-X-Desk | Modular ConsoleView (views/console-view.js)
 * OOPS MVC View Layer: Renders Local/Remote Desk IDs and Status Badges.
 */
(function (global) {
    'use strict';

    class ConsoleView {
        renderLocalIdentity(deskId, passcode) {
            const upper = String(deskId || '').toUpperCase();
            ['portal-local-device-id', 'local-device-id', 'ribbon-local-desk-id', 'drawer-local-desk-id'].forEach(id => {
                const el = document.getElementById(id);
                if (el) el.textContent = upper;
            });
            const passEl = document.getElementById('portal-local-one-time-pass');
            if (passEl && passcode) passEl.textContent = passcode;
        }
    }

    global.ConsoleView = ConsoleView;
})(typeof window !== 'undefined' ? window : globalThis);
