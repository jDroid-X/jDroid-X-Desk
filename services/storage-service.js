/**
 * jDroid-X-Desk | Unified Storage Service Platform Adapter
 * Architecture: OOPS-Based MVC Service Layer
 * Responsibilities: Centralizes all persistent key-value storage, automatic JSON
 * serialization/deserialization, namespace prefix isolation ('jdx_'), and safe
 * in-memory fallback when localStorage is restricted or unavailable.
 *
 * Replaces scattered raw window.localStorage calls across Controllers and Models.
 */

(function (global) {
    'use strict';

    class StorageService {
        constructor(namespace = 'jdx_') {
            this.namespace = namespace;
            this.memoryFallback = new Map();
            this.isLocalStorageAvailable = this._checkStorage();
        }

        /**
         * Verifies localStorage accessibility (e.g. not blocked by private mode)
         * @returns {boolean}
         */
        _checkStorage() {
            try {
                if (typeof window === 'undefined' || !window.localStorage) return false;
                const testKey = `__${this.namespace}test__`;
                window.localStorage.setItem(testKey, '1');
                window.localStorage.removeItem(testKey);
                return true;
            } catch (_) {
                return false;
            }
        }

        _formatKey(key) {
            return key.startsWith(this.namespace) ? key : `${this.namespace}${key}`;
        }

        /**
         * Retrieve and parse stored item
         * @param {string} key 
         * @param {any} defaultValue 
         * @returns {any}
         */
        get(key, defaultValue = null) {
            const fullKey = this._formatKey(key);
            let raw = null;

            if (this.isLocalStorageAvailable) {
                try {
                    raw = window.localStorage.getItem(fullKey);
                } catch (_) {
                    raw = this.memoryFallback.get(fullKey);
                }
            } else {
                raw = this.memoryFallback.get(fullKey);
            }

            if (raw === null || raw === undefined) {
                return defaultValue;
            }

            try {
                return JSON.parse(raw);
            } catch (_) {
                return raw; // Return raw string if not JSON
            }
        }

        /**
         * Persist item with automatic serialization
         * @param {string} key 
         * @param {any} value 
         */
        set(key, value) {
            const fullKey = this._formatKey(key);
            const serialized = typeof value === 'string' ? value : JSON.stringify(value);

            if (this.isLocalStorageAvailable) {
                try {
                    window.localStorage.setItem(fullKey, serialized);
                } catch (_) {
                    this.memoryFallback.set(fullKey, serialized);
                }
            } else {
                this.memoryFallback.set(fullKey, serialized);
            }
        }

        /**
         * Remove stored item
         * @param {string} key 
         */
        remove(key) {
            const fullKey = this._formatKey(key);
            if (this.isLocalStorageAvailable) {
                try {
                    window.localStorage.removeItem(fullKey);
                } catch (_) {
                    this.memoryFallback.delete(fullKey);
                }
            }
            this.memoryFallback.delete(fullKey);
        }

        /**
         * Clear all items within this namespace
         */
        clear() {
            if (this.isLocalStorageAvailable) {
                try {
                    const keysToRemove = [];
                    for (let i = 0; i < window.localStorage.length; i++) {
                        const k = window.localStorage.key(i);
                        if (k && k.startsWith(this.namespace)) {
                            keysToRemove.push(k);
                        }
                    }
                    keysToRemove.forEach(k => window.localStorage.removeItem(k));
                } catch (_) {
                    // Ignore storage access error
                }
            }
            this.memoryFallback.clear();
        }
    }

    // Export as Universal Module (Node.js CommonJS & Browser Window)
    if (typeof module !== 'undefined' && module.exports) {
        module.exports = StorageService;
    } else {
        global.StorageService = StorageService;
        global.storageService = new StorageService();
    }
})(typeof window !== 'undefined' ? window : global);
