/**
 * jDroid-X-Desk | Modular SettingsView (views/settings-view.js)
 * OOPS MVC View Layer: Renders Settings & HITL Permission Profiles.
 */
(function (global) {
    'use strict';

    class SettingsView {
        renderPermissionProfiles(containerEl, profiles = [], onSelect = null) {
            if (!containerEl || !global.uiComponents) return;
            const items = profiles.map(p => ({
                id: p.id,
                title: p.name,
                detail: p.description || 'HITL Permission Profile',
                badge: p.default ? 'DEFAULT' : 'CUSTOM',
                category: p.category || 'GENERAL'
            }));
            global.uiComponents.renderListBox(containerEl, items, { onSelect });
        }
    }

    global.SettingsView = SettingsView;
})(typeof window !== 'undefined' ? window : globalThis);
