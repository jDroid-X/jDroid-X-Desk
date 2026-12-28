/**
 * jDroid-X-Desk | Unified Reusable UI/UX Component Engine
 * Architecture: OOPS-Based MVC View Helper
 * Provides: Validated Textbox, On/Off Switch, Left/Right Toggle, 3D Flipper,
 * ListBox with Details & Dropdown, Multi-Option Dialog, and Bottom-Right
 * Slide-In/Out Notifications with Interactive Options.
 */
(function (global) {
    'use strict';

    class UiComponentEngine {
        constructor() {
            this._validators = {
                required: (v) => String(v || '').trim().length > 0 || 'This field is required.',
                deskId: (v) => /^(?:(?:JXD|JDX)-)?\d{3}[-\s]?\d{3}[-\s]?\d{3}$|^(?:JXD|JDX)-[A-Z0-9-]{4,}$/i.test(String(v || '').trim()) || 'Enter a valid 9-digit Desk ID or JXD code.',
                email: (v) => /^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(String(v || '').trim()) || 'Enter a valid email address.',
                mac: (v) => /^([0-9A-F]{2}[:-]){5}([0-9A-F]{2})$/i.test(String(v || '').trim()) || 'Enter a valid MAC address (AA:BB:CC:DD:EE:FF).',
                port: (v) => {
                    const n = Number(v);
                    return (Number.isInteger(n) && n >= 1 && n <= 65535) || 'Port must be between 1 and 65535.';
                },
                url: (v) => /^https?:\/\/.+/i.test(String(v || '').trim()) || 'URL must start with http:// or https://'
            };
        }

        validateInput(inputEl, rules = ['required']) {
            if (!inputEl) return { valid: false, message: 'Input not found' };
            const val = inputEl.value;
            let errorMsg = '';
            for (const rule of rules) {
                const fn = typeof rule === 'function' ? rule : this._validators[rule];
                if (fn) {
                    const res = fn(val);
                    if (res !== true) {
                        errorMsg = res;
                        break;
                    }
                }
            }
            const parent = inputEl.parentElement;
            let msgEl = parent ? parent.querySelector('.ui-validation-msg') : null;
            if (errorMsg) {
                inputEl.classList.add('input-invalid');
                if (parent && !msgEl) {
                    msgEl = document.createElement('div');
                    msgEl.className = 'ui-validation-msg';
                    parent.appendChild(msgEl);
                }
                if (msgEl) msgEl.textContent = errorMsg;
                return { valid: false, message: errorMsg };
            }
            inputEl.classList.remove('input-invalid');
            if (msgEl) msgEl.remove();
            return { valid: true, message: '' };
        }

        bindSwitch(inputEl, onChange) {
            if (!inputEl) return;
            inputEl.addEventListener('change', () => {
                if (typeof onChange === 'function') onChange(Boolean(inputEl.checked), inputEl);
            });
        }

        bindToggleLR(containerEl, onChange) {
            if (!containerEl) return;
            const buttons = containerEl.querySelectorAll('[data-toggle-value]');
            buttons.forEach(btn => {
                btn.addEventListener('click', () => {
                    buttons.forEach(b => b.classList.remove('active'));
                    btn.classList.add('active');
                    if (typeof onChange === 'function') onChange(btn.getAttribute('data-toggle-value'), btn);
                });
            });
        }

        bindFlipper(containerEl, triggerSelector = '[data-flip-trigger]') {
            if (!containerEl) return;
            const card = containerEl.querySelector('.ui-flipper-card');
            if (!card) return;
            containerEl.querySelectorAll(triggerSelector).forEach(btn => {
                btn.addEventListener('click', () => card.classList.toggle('is-flipped'));
            });
        }

        renderListBox(containerEl, items = [], options = {}) {
            if (!containerEl) return;
            const categories = ['ALL', ...Array.from(new Set(items.map(i => i.category).filter(Boolean)))];
            const filterHtml = categories.length > 1 ? `
                <div class="ui-listbox-toolbar">
                    <select class="ui-listbox-dropdown" aria-label="Filter items">
                        ${categories.map(c => `<option value="${this._esc(c)}">${this._esc(c)}</option>`).join('')}
                    </select>
                </div>` : '';

            containerEl.innerHTML = `
                <div class="ui-list-box">
                    ${filterHtml}
                    <div class="ui-list-items"></div>
                </div>`;

            const listWrap = containerEl.querySelector('.ui-list-items');
            const dropdown = containerEl.querySelector('.ui-listbox-dropdown');

            const draw = (filterCat = 'ALL') => {
                const filtered = filterCat === 'ALL' ? items : items.filter(i => i.category === filterCat);
                listWrap.innerHTML = filtered.length === 0
                    ? '<div class="ui-list-empty">No matching items.</div>'
                    : filtered.map((item, idx) => `
                        <div class="ui-list-item ${item.selected ? 'active' : ''}" data-item-id="${this._esc(item.id || idx)}">
                            <div class="ui-list-main">
                                <div class="ui-list-title">${this._esc(item.title || '')}</div>
                                <div class="ui-list-detail">${this._esc(item.detail || '')}</div>
                            </div>
                            ${item.badge ? `<span class="ui-list-badge">${this._esc(item.badge)}</span>` : ''}
                        </div>`).join('');

                listWrap.querySelectorAll('.ui-list-item').forEach(row => {
                    row.addEventListener('click', () => {
                        listWrap.querySelectorAll('.ui-list-item').forEach(r => r.classList.remove('active'));
                        row.classList.add('active');
                        const id = row.getAttribute('data-item-id');
                        const found = filtered.find((x, i) => String(x.id || i) === id);
                        if (found && typeof options.onSelect === 'function') options.onSelect(found);
                    });
                });
            };

            if (dropdown) {
                dropdown.addEventListener('change', () => draw(dropdown.value));
            }
            draw('ALL');
        }

        showOptionDialog({ title = 'Select Option', message = '', options = [], onClose = null } = {}) {
            const existing = document.getElementById('jdx-dynamic-option-dialog');
            if (existing) existing.remove();

            const overlay = document.createElement('div');
            overlay.id = 'jdx-dynamic-option-dialog';
            overlay.className = 'modal-overlay active';
            overlay.innerHTML = `
                <div class="modal-card" role="dialog" aria-modal="true" style="max-width:440px;">
                    <div class="modal-header">
                        <h3>${this._esc(title)}</h3>
                        <button type="button" class="toast-close-btn" data-dialog-close>&times;</button>
                    </div>
                    <div class="modal-body">
                        <p style="margin-bottom:1rem;">${this._esc(message)}</p>
                        <div class="ui-dialog-options">
                            ${options.map((opt, idx) => `
                                <button type="button" class="btn ${opt.variant === 'primary' ? 'btn-primary' : opt.variant === 'danger' ? 'btn-danger' : 'btn-secondary'}" data-opt-idx="${idx}">
                                    ${this._esc(opt.label || 'Option')}
                                </button>`).join('')}
                        </div>
                    </div>
                </div>`;

            const close = () => {
                overlay.remove();
                if (typeof onClose === 'function') onClose();
            };

            overlay.querySelector('[data-dialog-close]').addEventListener('click', close);
            overlay.addEventListener('click', (e) => { if (e.target === overlay) close(); });
            overlay.querySelectorAll('[data-opt-idx]').forEach(btn => {
                btn.addEventListener('click', () => {
                    const opt = options[Number(btn.getAttribute('data-opt-idx'))];
                    close();
                    if (opt && typeof opt.onClick === 'function') opt.onClick();
                });
            });

            document.body.appendChild(overlay);
            return overlay;
        }

        notifyBottomRight({ title = 'Notification', message = '', type = 'info', duration = 5000, actions = [] } = {}) {
            let container = document.getElementById('toast-container') || document.querySelector('.toast-overlay-container');
            if (!container) {
                container = document.createElement('div');
                container.id = 'toast-container';
                container.className = 'toast-overlay-container';
                document.body.appendChild(container);
            }

            const card = document.createElement('div');
            card.className = `toast-card toast-${type} toast-slide-in`;
            card.innerHTML = `
                <div class="toast-content" style="flex:1;">
                    <div class="toast-title">${this._esc(title)}</div>
                    <div class="toast-desc">${this._esc(message)}</div>
                    ${actions.length ? `<div class="toast-actions">${actions.map((a, i) => `<button type="button" class="toast-action-btn ${this._esc(a.variant || '')}" data-toast-act="${i}">${this._esc(a.label)}</button>`).join('')}</div>` : ''}
                </div>
                <button type="button" class="toast-close-btn" aria-label="Dismiss">&times;</button>`;

            const dismiss = () => {
                card.classList.remove('toast-slide-in');
                card.classList.add('toast-slide-out');
                setTimeout(() => card.remove(), 260);
            };

            card.querySelector('.toast-close-btn').addEventListener('click', dismiss);
            card.querySelectorAll('[data-toast-act]').forEach(btn => {
                btn.addEventListener('click', () => {
                    const act = actions[Number(btn.getAttribute('data-toast-act'))];
                    if (act && typeof act.onClick === 'function') act.onClick();
                    dismiss();
                });
            });

            container.appendChild(card);
            if (duration > 0) setTimeout(dismiss, duration);
            return card;
        }

        _esc(str) {
            return String(str).replace(/[&<>"']/g, (ch) => ({
                '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;'
            }[ch]));
        }
    }

    global.UiComponentEngine = UiComponentEngine;
    global.uiComponents = new UiComponentEngine();
})(typeof window !== 'undefined' ? window : globalThis);
