/**
 * jDroid-X-Desk | Modular TouchInputController (controllers/touch-input-controller.js)
 * OOPS MVC Controller Layer: Mobile & Tablet Touch Gestures, Trackpad Mode, Pinch Zoom & Virtual Keyboard Bridge.
 */
(function (global) {
    'use strict';

    class TouchInputController {
        constructor(options = {}) {
            this.getCoords = options.getCoords || (() => ({ x: 0, y: 0, frameW: 0, frameH: 0 }));
            this.sendInput = options.sendInput || (() => {});
            this.isStreamActive = options.isStreamActive || (() => false);
            this.isWhiteboardActive = options.isWhiteboardActive || (() => false);
            this.onZoomChange = options.onZoomChange || (() => {});

            this.config = {
                longPressMs: 520,
                tapMoveThresholdPx: 10,
                trackpadSensitivity: 1.6,
                moveThrottleMs: 25,
                pinchMin: 1.0,
                pinchMax: 3.0
            };
            this.mode = 'direct'; // 'direct' | 'trackpad'
            this.zoomScale = 1.0;
            this.cursorX = 0;
            this.cursorY = 0;
            this._boundElements = new WeakSet();
            this._kbdBound = false;
            if (options.config) this.configure(options.config);
        }

        configure(cfg = {}) {
            if (!cfg || typeof cfg !== 'object') return;
            if (cfg.defaultTouchMode === 'direct' || cfg.defaultTouchMode === 'trackpad') this.mode = cfg.defaultTouchMode;
            if (Number(cfg.touchLongPressMs) >= 200) this.config.longPressMs = Number(cfg.touchLongPressMs);
            if (Number(cfg.touchMoveThresholdPx) >= 2) this.config.tapMoveThresholdPx = Number(cfg.touchMoveThresholdPx);
            if (Number(cfg.trackpadSensitivity) >= 0.3) this.config.trackpadSensitivity = Number(cfg.trackpadSensitivity);
            if (Number(cfg.touchMoveThrottleMs) >= 8) this.config.moveThrottleMs = Number(cfg.touchMoveThrottleMs);
            if (Number(cfg.pinchMaxZoom) >= 1.2) this.config.pinchMax = Number(cfg.pinchMaxZoom);
        }

        setMode(mode) {
            this.mode = (mode === 'trackpad') ? 'trackpad' : 'direct';
            return this.mode;
        }

        toggleMode() {
            return this.setMode(this.mode === 'direct' ? 'trackpad' : 'direct');
        }

        resetZoom(element) {
            this.zoomScale = 1.0;
            if (element) element.style.transform = '';
            this.onZoomChange(this.zoomScale);
        }

        bindElement(element) {
            if (!element || this._boundElements.has(element)) return;
            this._boundElements.add(element);

            let startX = 0, startY = 0, lastX = 0, lastY = 0;
            let moved = false;
            let dragDownSent = false;
            let longPressTimer = null;
            let lastMoveTs = 0;
            let twoFingerMidY = 0;
            let pinchStartDist = 0;
            let pinchStartScale = 1.0;
            let twoFingerMoved = false;

            const clearLongPress = () => {
                if (longPressTimer) {
                    clearTimeout(longPressTimer);
                    longPressTimer = null;
                }
            };

            const getFrameSize = () => {
                const w = element.videoWidth || element.naturalWidth || element.width || element.clientWidth || 1;
                const h = element.videoHeight || element.naturalHeight || element.height || element.clientHeight || 1;
                return { fw: Math.round(w), fh: Math.round(h) };
            };

            element.addEventListener('touchstart', (e) => {
                if (!this.isStreamActive() || this.isWhiteboardActive()) return;
                e.preventDefault();

                if (e.touches.length === 2) {
                    clearLongPress();
                    twoFingerMoved = false;
                    const t0 = e.touches[0], t1 = e.touches[1];
                    twoFingerMidY = (t0.clientY + t1.clientY) / 2;
                    pinchStartDist = Math.hypot(t1.clientX - t0.clientX, t1.clientY - t0.clientY) || 1;
                    pinchStartScale = this.zoomScale;
                    return;
                }

                if (e.touches.length !== 1) return;
                const t = e.touches[0];
                startX = lastX = t.clientX;
                startY = lastY = t.clientY;
                moved = false;
                dragDownSent = false;

                if (this.mode === 'direct') {
                    const pt = this.getCoords(t);
                    this.cursorX = pt.x;
                    this.cursorY = pt.y;
                    this.sendInput({ type: 'mouse', action: 'move', x: pt.x, y: pt.y, frameW: pt.frameW, frameH: pt.frameH });

                    longPressTimer = setTimeout(() => {
                        if (!moved) {
                            moved = true;
                            try { navigator.vibrate?.(18); } catch (_) {}
                            this.sendInput({ type: 'mouse', action: 'click', x: pt.x, y: pt.y, frameW: pt.frameW, frameH: pt.frameH, btn: 'Right' });
                        }
                    }, this.config.longPressMs);
                }
            }, { passive: false });

            element.addEventListener('touchmove', (e) => {
                if (!this.isStreamActive() || this.isWhiteboardActive()) return;
                e.preventDefault();

                if (e.touches.length === 2) {
                    const t0 = e.touches[0], t1 = e.touches[1];
                    const dist = Math.hypot(t1.clientX - t0.clientX, t1.clientY - t0.clientY) || 1;
                    const midY = (t0.clientY + t1.clientY) / 2;

                    // Pinch zoom if finger spread changes noticeably
                    if (Math.abs(dist - pinchStartDist) > 16) {
                        twoFingerMoved = true;
                        const nextScale = Math.max(this.config.pinchMin, Math.min(this.config.pinchMax, pinchStartScale * (dist / pinchStartDist)));
                        this.zoomScale = Number(nextScale.toFixed(2));
                        element.style.transform = this.zoomScale > 1.02 ? `scale(${this.zoomScale})` : '';
                        this.onZoomChange(this.zoomScale);
                    }

                    // 2-finger vertical scroll
                    const dy = midY - twoFingerMidY;
                    if (Math.abs(dy) >= 14) {
                        twoFingerMoved = true;
                        twoFingerMidY = midY;
                        const { fw, fh } = getFrameSize();
                        this.sendInput({
                            type: 'wheel',
                            action: 'wheel',
                            x: this.cursorX,
                            y: this.cursorY,
                            frameW: fw,
                            frameH: fh,
                            delta: dy > 0 ? 120 : -120
                        });
                    }
                    return;
                }

                if (e.touches.length !== 1) return;
                const t = e.touches[0];
                const distFromStart = Math.hypot(t.clientX - startX, t.clientY - startY);
                if (distFromStart > this.config.tapMoveThresholdPx) {
                    if (!moved) {
                        moved = true;
                        clearLongPress();
                        if (this.mode === 'direct' && !dragDownSent) {
                            dragDownSent = true;
                            const startPt = this.getCoords({ clientX: startX, clientY: startY });
                            this.sendInput({ type: 'mouse', action: 'down', x: startPt.x, y: startPt.y, frameW: startPt.frameW, frameH: startPt.frameH, btn: 'Left' });
                        }
                    }
                }

                const now = performance.now();
                if (now - lastMoveTs < this.config.moveThrottleMs) return;
                lastMoveTs = now;

                if (this.mode === 'trackpad') {
                    const { fw, fh } = getFrameSize();
                    const sens = this.config.trackpadSensitivity;
                    this.cursorX = Math.max(0, Math.min(fw, Math.round(this.cursorX + (t.clientX - lastX) * sens)));
                    this.cursorY = Math.max(0, Math.min(fh, Math.round(this.cursorY + (t.clientY - lastY) * sens)));
                    lastX = t.clientX;
                    lastY = t.clientY;
                    this.sendInput({ type: 'mouse', action: 'move', x: this.cursorX, y: this.cursorY, frameW: fw, frameH: fh });
                } else if (moved) {
                    const pt = this.getCoords(t);
                    this.cursorX = pt.x;
                    this.cursorY = pt.y;
                    this.sendInput({ type: 'mouse', action: 'move', x: pt.x, y: pt.y, frameW: pt.frameW, frameH: pt.frameH });
                }
            }, { passive: false });

            element.addEventListener('touchend', (e) => {
                if (!this.isStreamActive() || this.isWhiteboardActive()) return;
                e.preventDefault();
                clearLongPress();

                // 2-finger tap -> Right Click in Trackpad mode
                if (e.touches.length === 0 && e.changedTouches.length === 2 && !twoFingerMoved) {
                    const { fw, fh } = getFrameSize();
                    this.sendInput({ type: 'mouse', action: 'click', x: this.cursorX, y: this.cursorY, frameW: fw, frameH: fh, btn: 'Right' });
                    return;
                }

                if (dragDownSent) {
                    const t = e.changedTouches[0] || { clientX: lastX, clientY: lastY };
                    const pt = this.getCoords(t);
                    this.sendInput({ type: 'mouse', action: 'up', x: pt.x, y: pt.y, frameW: pt.frameW, frameH: pt.frameH, btn: 'Left' });
                    dragDownSent = false;
                    return;
                }

                if (!moved && e.changedTouches && e.changedTouches.length === 1) {
                    if (this.mode === 'trackpad') {
                        const { fw, fh } = getFrameSize();
                        this.sendInput({ type: 'mouse', action: 'click', x: this.cursorX, y: this.cursorY, frameW: fw, frameH: fh, btn: 'Left' });
                    } else {
                        const t = e.changedTouches[0];
                        const pt = this.getCoords(t);
                        this.cursorX = pt.x;
                        this.cursorY = pt.y;
                        this.sendInput({ type: 'mouse', action: 'click', x: pt.x, y: pt.y, frameW: pt.frameW, frameH: pt.frameH, btn: 'Left' });
                    }
                }
            }, { passive: false });

            element.addEventListener('touchcancel', () => {
                clearLongPress();
                if (dragDownSent) {
                    const { fw, fh } = getFrameSize();
                    this.sendInput({ type: 'mouse', action: 'up', x: this.cursorX, y: this.cursorY, frameW: fw, frameH: fh, btn: 'Left' });
                    dragDownSent = false;
                }
            });
        }

        bindVirtualKeyboard(inputEl, sendAdminCmd) {
            if (!inputEl || this._kbdBound) return;
            this._kbdBound = true;

            inputEl.addEventListener('input', () => {
                if (!this.isStreamActive()) return;
                const val = inputEl.value;
                if (val) {
                    this.sendInput({ type: 'text', text: val });
                    inputEl.value = '';
                }
            });

            inputEl.addEventListener('keydown', (e) => {
                if (!this.isStreamActive()) return;
                if (e.key === 'Backspace' || e.key === 'Enter' || e.key === 'Tab' || e.key === 'Escape' || e.key.startsWith('Arrow')) {
                    this.sendInput({ type: 'key', action: 'down', keyCode: e.keyCode, key: e.key });
                    this.sendInput({ type: 'key', action: 'up', keyCode: e.keyCode, key: e.key });
                    e.preventDefault();
                }
            });

            const bar = document.getElementById('mobile-special-keys-bar');
            if (bar && typeof sendAdminCmd === 'function') {
                bar.querySelectorAll('[data-special-cmd]').forEach((btn) => {
                    btn.addEventListener('click', () => {
                        const cmd = btn.getAttribute('data-special-cmd');
                        if (cmd === 'hide') {
                            bar.classList.add('hidden');
                            inputEl.blur();
                            return;
                        }
                        if (cmd) sendAdminCmd(cmd);
                    });
                });
            }
        }
    }

    global.TouchInputController = TouchInputController;
})(typeof window !== 'undefined' ? window : globalThis);
