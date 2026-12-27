/**
 * jDroid-X-Desk | Modular FleetModel (models/fleet-model.js)
 * OOPS MVC Model Layer: Managed Devices, Groups, and Batch Pagination.
 */
(function (global) {
    'use strict';

    class FleetModel {
        constructor() {
            this.devices = [];
            this.groups = [];
            this.batchLimit = 8;
        }

        async fetchDevices(page = 1, limit = this.batchLimit) {
            const api = (typeof window !== 'undefined' && window.apiClient) ? window.apiClient : null;
            if (!api) return [];
            const res = await api.get(`/api/devices?page=${page}&limit=${limit}`);
            if (res && res.success && Array.isArray(res.data)) {
                this.devices = res.data;
            }
            return this.devices;
        }
    }

    global.FleetModel = FleetModel;
})(typeof window !== 'undefined' ? window : globalThis);
