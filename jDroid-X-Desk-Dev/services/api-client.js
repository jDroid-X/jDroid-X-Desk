/**
 * jDroid-X-Desk | Unified API Client Platform Adapter
 * Architecture: OOPS-Based MVC Service Layer
 * Responsibilities: Centralizes all HTTP/REST network requests, header injection,
 * automatic exponential backoff, JSON payload serialization, and typed error handling.
 *
 * Replaces scattered raw fetch() calls across Controllers and Models.
 */

(function (global) {
    'use strict';

    class ApiClient {
        constructor(config = {}) {
            this.baseUrl = config.baseUrl || '';
            this.timeoutMs = config.timeoutMs || 8000;
            this.maxRetries = config.maxRetries !== undefined ? config.maxRetries : 2;
            this.defaultHeaders = {
                'Content-Type': 'application/json',
                'Accept': 'application/json',
                ...(config.headers || {})
            };
        }

        /**
         * Low-level HTTP Request returning raw Fetch Response with Timeout and Retry
         * @param {string} endpoint
         * @param {Object} options
         * @param {number} retriesLeft
         * @returns {Promise<Response>}
         */
        async rawRequest(endpoint, options = {}, retriesLeft = this.maxRetries) {
            const url = this._resolveUrl(endpoint);
            const method = (options.method || 'GET').toUpperCase();
            const headers = { ...(options.headers || {}) };

            const controller = typeof AbortController !== 'undefined' ? new AbortController() : null;
            const effectiveTimeout = (typeof options.timeout === 'number' && options.timeout > 0) ? options.timeout : this.timeoutMs;
            const timeoutId = controller ? setTimeout(() => controller.abort(), effectiveTimeout) : null;

            const fetchOptions = {
                ...options,
                method,
                headers,
                ...(controller ? { signal: controller.signal } : {})
            };

            if (fetchOptions.body && typeof fetchOptions.body !== 'string' && !(fetchOptions.body instanceof FormData) && !(fetchOptions.body instanceof Blob) && !(fetchOptions.body instanceof ArrayBuffer) && !ArrayBuffer.isView(fetchOptions.body)) {
                fetchOptions.body = JSON.stringify(fetchOptions.body);
                if (!fetchOptions.headers['Content-Type']) {
                    fetchOptions.headers['Content-Type'] = 'application/json';
                }
            }

            try {
                const response = await fetch(url, fetchOptions);
                if (timeoutId) clearTimeout(timeoutId);
                return response;
            } catch (error) {
                if (timeoutId) clearTimeout(timeoutId);
                const isIdempotent = ['GET', 'HEAD', 'PUT', 'DELETE'].includes(method);
                const isNetworkError = error.name === 'AbortError' || error.name === 'TypeError';
                if (retriesLeft > 0 && isIdempotent && isNetworkError) {
                    const backoff = (this.maxRetries - retriesLeft + 1) * 300;
                    await new Promise(res => setTimeout(res, backoff));
                    return this.rawRequest(endpoint, options, retriesLeft - 1);
                }
                throw error;
            }
        }

        /**
         * Generic HTTP Request with Timeout, JSON Parsing, and Retry Logic
         * @param {string} endpoint - API endpoint route (e.g. '/api/settings')
         * @param {Object} options - Standard fetch options (method, headers, body)
         * @param {number} retriesLeft - Remaining retry attempts
         * @returns {Promise<any>}
         */
        async request(endpoint, options = {}, retriesLeft = this.maxRetries) {
            const headers = { ...this.defaultHeaders, ...(options.headers || {}) };
            if (options.body instanceof FormData) {
                delete headers['Content-Type'];
            }
            const response = await this.rawRequest(endpoint, { ...options, headers }, retriesLeft);

            if (response.status === 204) {
                return { success: true, status: 204 };
            }

            const contentType = response.headers.get('content-type') || '';
            let data = null;
            if (contentType.includes('application/json')) {
                data = await response.json();
            } else if (contentType.includes('text/')) {
                data = await response.text();
            } else {
                data = await response.blob();
            }

            if (!response.ok) {
                const errorMsg = (data && data.error) || response.statusText || `HTTP Error ${response.status}`;
                const err = new Error(errorMsg);
                err.status = response.status;
                err.data = data;
                throw err;
            }

            return data;
        }

        async get(endpoint, headers = {}) {
            return this.request(endpoint, { method: 'GET', headers });
        }

        async post(endpoint, body = {}, headers = {}) {
            return this.request(endpoint, { method: 'POST', body, headers });
        }

        async put(endpoint, body = {}, headers = {}) {
            return this.request(endpoint, { method: 'PUT', body, headers });
        }

        async delete(endpoint, headers = {}) {
            return this.request(endpoint, { method: 'DELETE', headers });
        }

        _resolveUrl(endpoint) {
            if (!this.baseUrl || endpoint.startsWith('http://') || endpoint.startsWith('https://')) {
                return endpoint;
            }
            const cleanBase = this.baseUrl.replace(/\/+$/, '');
            const cleanPath = endpoint.replace(/^\/+/, '');
            return `${cleanBase}/${cleanPath}`;
        }
    }

    // Export as Universal Module (Node.js CommonJS & Browser Window)
    if (typeof module !== 'undefined' && module.exports) {
        module.exports = ApiClient;
    } else {
        global.ApiClient = ApiClient;
        global.apiClient = new ApiClient();
    }
})(typeof window !== 'undefined' ? window : global);
