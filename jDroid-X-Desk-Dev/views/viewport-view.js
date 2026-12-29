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

        setTouchModeState(mode = 'direct') {
            const btn = document.getElementById('dock-btn-touch-mode');
            if (!btn) return;
            const isTrackpad = mode === 'trackpad';
            btn.classList.toggle('is-active', isTrackpad);
            btn.title = isTrackpad ? 'Touch Mode: Trackpad (Click for Direct Touch)' : 'Touch Mode: Direct Touch (Click for Trackpad)';
            const icon = btn.querySelector('i');
            if (icon) icon.className = isTrackpad ? 'fa-solid fa-hand-pointer' : 'fa-solid fa-fingerprint';
        }

        setStreamActiveUI(isActive) {
            if (typeof document !== 'undefined' && document.body) {
                document.body.classList.toggle('stream-active', !!isActive);
            }
        }

        applyResponsiveBreakpoints(mobileBp = 520, tabletBp = 768) {
            if (typeof window === 'undefined' || typeof document === 'undefined') return 'desktop';
            const mBp = Math.max(320, Number(mobileBp) || 520);
            const tBp = Math.max(mBp + 1, Number(tabletBp) || 768);
            const w = window.innerWidth || document.documentElement.clientWidth || 1280;
            const h = window.innerHeight || document.documentElement.clientHeight || 720;
            const tier = w < mBp ? 'mobile' : (w <= 1024 || w < tBp ? 'tablet' : 'desktop');
            const orient = w >= h ? 'landscape' : 'portrait';
            document.documentElement.dataset.deviceTier = tier;
            document.documentElement.dataset.orientation = orient;
            return tier;
        }
    }

    global.ViewportView = ViewportView;
})(typeof window !== 'undefined' ? window : globalThis);
