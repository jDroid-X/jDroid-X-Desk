/**
 * jDroid-X-Desk | Modular AppController (controllers/app-controller.js)
 * OOPS MVC Controller Layer: Coordinates Models, Views, and Navigation.
 */
(function (global) {
    'use strict';

    class ModularAppController {
        constructor() {
            this.systemModel = global.SystemModel ? new global.SystemModel() : null;
            this.settingsModel = global.SettingsModel ? new global.SettingsModel() : null;
            this.fleetModel = global.FleetModel ? new global.FleetModel() : null;
            this.consoleView = global.ConsoleView ? new global.ConsoleView() : null;
        }
    }

    global.ModularAppController = ModularAppController;
})(typeof window !== 'undefined' ? window : globalThis);
