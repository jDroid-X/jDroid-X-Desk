/**
 * jDroid-X-Desk | Modular ViewportView (views/viewport-view.js)
 * OOPS MVC View Layer: Remote Desktop Canvas & Stream Telemetry HUD.
 */
(function (global) {
    'use strict';

    class ViewportView {
        constructor(canvasId = 'remote-stream-canvas') {
            this.canvasId = canvasId;
            this.fitMode = 'contain';
        }

        getCanvas() {
            return document.getElementById(this.canvasId);
        }

        setStreamStatus(text, isActive = false) {
            const el = document.getElementById('viewport-stream-status');
            if (el) {
                el.textContent = text;
                el.classList.toggle('status-online', isActive);
            }
        }

        setControlState(enabled, bridgeActive = false) {
            const pill = document.getElementById('dock-control-status-pill');
            const toggleBtn = document.getElementById('dock-btn-control-toggle');
            if (pill) {
                if (!enabled) {
                    pill.textContent = 'View-Only (Paused)';
                    pill.className = 'dock-status-pill is-paused';
                } else if (bridgeActive) {
                    pill.textContent = 'OS Control Active';
                    pill.className = 'dock-status-pill is-active';
                } else {
                    pill.textContent = 'Web Control Relay';
                    pill.className = 'dock-status-pill is-relay';
                }
            }
            if (toggleBtn) {
                toggleBtn.classList.toggle('is-active', !!enabled);
                toggleBtn.title = enabled ? 'Control Enabled (Click to Switch to View-Only)' : 'View-Only Mode (Click to Enable Control)';
                const icon = toggleBtn.querySelector('i');
                if (icon) icon.className = enabled ? 'fa-solid fa-computer-mouse' : 'fa-solid fa-eye';
            }
        }

        setFitMode(fitMode = 'contain') {
            const normalized = (fitMode === 'actual' || fitMode === 'fill' || fitMode === 'contain') ? fitMode : 'contain';
            this.fitMode = normalized;
            const video = document.getElementById('live-screen-video');
            const canvas = document.getElementById('remote-stream-canvas');
            const viewport = document.getElementById('remote-black-viewport');
            const fitBtn = document.getElementById('dock-btn-fit-toggle');
            const orientBtn = document.getElementById('ribbon-btn-orientation');
            const isActual = normalized === 'actual';
            if (viewport) viewport.classList.toggle('viewport-actual-size', isActual);
            [video, canvas].forEach(el => {
                if (!el) return;
                el.classList.toggle('viewport-scale-actual', isActual);
                el.style.objectFit = isActual ? 'none' : normalized;
            });
            const labelMap = {
                contain: 'Smart Fit (Aspect Ratio)',
                actual: '1:1 Actual Size (Scrollable)',
                fill: 'Stretch to Viewport (Fill)'
            };
            if (fitBtn) {
                fitBtn.classList.toggle('is-active', isActual);
                fitBtn.title = labelMap[normalized];
            }
            if (orientBtn) {
                orientBtn.title = `Display Scale: ${labelMap[normalized]}`;
            }
            return normalized;
        }

        toggleDockCollapsed() {
            const dock = document.getElementById('floating-control-dock');
            if (dock) dock.classList.toggle('is-collapsed');
        }
    }

    global.ViewportView = ViewportView;
})(typeof window !== 'undefined' ? window : globalThis);
