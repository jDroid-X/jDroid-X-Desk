/**
 * ==============================================================================
 * jDroid-X-Desk | Same-WiFi Zone & 10-Type Device Segregation View
 * OOPS MVC View Layer (views/wifi-zone-view.js) — Passive Renderer + API Delegator
 * ==============================================================================
 */
(function (global) {
    'use strict';

    class WifiZoneView {
        constructor() {
            this.activeFilterType = '';
            this.zoneData = null;
            this.peersData = null;
            this.iceProbe = { localLanLikely: null, rttMs: null };
        }

        async probeLocalIceRtt() {
            if (typeof RTCPeerConnection === 'undefined') return this.iceProbe;
            const t0 = performance.now();
            return new Promise((resolve) => {
                let settled = false;
                const finish = (likely) => {
                    if (settled) return;
                    settled = true;
                    this.iceProbe = { localLanLikely: likely, rttMs: Math.round(performance.now() - t0) };
                    resolve(this.iceProbe);
                };
                try {
                    const pc = new RTCPeerConnection({ iceServers: [] });
                    pc.createDataChannel('jdx-zone-probe');
                    pc.onicecandidate = (e) => {
                        if (e && e.candidate && e.candidate.candidate) {
                            if (/typ host/i.test(e.candidate.candidate)) {
                                try { pc.close(); } catch (_) {}
                                finish(true);
                            }
                        } else if (!e.candidate) {
                            try { pc.close(); } catch (_) {}
                            finish(false);
                        }
                    };
                    pc.createOffer().then(o => pc.setLocalDescription(o)).catch(() => finish(false));
                    setTimeout(() => { try { pc.close(); } catch (_) {} finish(false); }, 1200);
                } catch (_) {
                    finish(false);
                }
            });
        }

        async refresh() {
            const api = global.apiClient;
            try {
                const q = this.activeFilterType ? `?deviceTypeCode=${encodeURIComponent(this.activeFilterType)}` : '';
                const [zRes, pRes] = await Promise.all([
                    api ? api.get('/api/lan/zone') : fetch('/api/lan/zone').then(r => r.json()),
                    api ? api.get(`/api/lan/peers${q}`) : fetch(`/api/lan/peers${q}`).then(r => r.json())
                ]);
                if (zRes && zRes.success) this.zoneData = zRes.data;
                if (pRes && pRes.success) this.peersData = pRes;
            } catch (err) {
                console.warn('[WifiZoneView] refresh warn:', err.message);
            }
            return { zone: this.zoneData, peers: this.peersData };
        }

        async updateLocationTag(locationTag, trustGroup) {
            const res = await fetch('/api/lan/location', {
                method: 'PUT',
                headers: { 'Content-Type': 'application/json' },
                body: JSON.stringify({ locationTag, trustGroup })
            }).then(r => r.json());
            if (res && res.success) await this.refresh();
            return res;
        }

        async registerBrowserClient(overrideDeskId = null) {
            if (typeof global.DeskIdentityCodec === 'undefined') return null;
            const ident = global.DeskIdentityCodec.getOrCreateBrowserIdentity();
            const appDeskId = (global.appController && typeof global.appController.getLocalDeviceId === 'function')
                ? global.appController.getLocalDeviceId()
                : '';
            const candidateId = overrideDeskId || appDeskId;
            const effectiveDeskId = (candidateId && global.DeskIdentityCodec.isValidDeskId(candidateId))
                ? candidateId
                : ident.deskId;
            await this.probeLocalIceRtt();
            try {
                const payload = {
                    deskId: effectiveDeskId,
                    deviceTypeCode: ident.deviceTypeCode,
                    locationTag: ident.locationTag || 'Web-Zone',
                    trustGroup: ident.trustGroup || 'Personal',
                    os: 'Web/PWA',
                    capabilities: { webrtc: true, localLanIce: !!this.iceProbe.localLanLikely }
                };
                const res = (global.apiClient && typeof global.apiClient.post === 'function')
                    ? await global.apiClient.post('/api/lan/zone/register', payload)
                    : await fetch('/api/lan/zone/register', {
                        method: 'POST',
                        headers: { 'Content-Type': 'application/json' },
                        body: JSON.stringify(payload)
                    }).then(r => r.json());
                return { ident: { ...ident, deskId: effectiveDeskId }, res };
            } catch (_) {
                return { ident: { ...ident, deskId: effectiveDeskId }, res: null };
            }
        }

        renderSummaryBadge(targetEl) {
            if (!targetEl || !this.zoneData) return;
            const z = this.zoneData.zone || {};
            const sameCount = (this.peersData && this.peersData.counts) ? this.peersData.counts.sameWifi : 0;
            const safeSsid = String(z.ssid || 'WiFi-LAN').replace(/[<>&"]/g, '');
            const safeLoc = String(this.zoneData.locationTag || safeSsid).replace(/[<>&"]/g, '');
            targetEl.textContent = `${this.zoneData.deviceTypeIcon || '🖥️'} ${safeLoc} • ${sameCount} Same-WiFi`;
            targetEl.title = `Zone: ${z.zoneId || ''} | Subnet: ${z.subnet || ''} | ID: ${this.zoneData.hostDeskId || ''}`;
        }

        renderZonePanel(containerEl, onSelectDeskId) {
            if (!containerEl || !this.zoneData) return;
            containerEl.textContent = '';
            const wrap = document.createElement('div');
            wrap.className = 'jdx-wifi-zone-panel';
            wrap.style.cssText = 'padding:12px;border:1px solid #e2e8f0;border-radius:10px;background:#f8fafc;color:#0f172a;font-size:13px;';

            const header = document.createElement('div');
            header.style.cssText = 'display:flex;justify-content:space-between;align-items:center;margin-bottom:8px;flex-wrap:wrap;gap:6px;';
            const title = document.createElement('strong');
            const z = this.zoneData.zone || {};
            title.textContent = `${this.zoneData.deviceTypeIcon || '🖥️'} ${this.zoneData.locationTag || z.ssid || 'WiFi Zone'} (${z.zoneId || 'ZONE'})`;
            const idBadge = document.createElement('span');
            idBadge.style.cssText = 'font-family:monospace;background:#e0f2fe;color:#0369a1;padding:2px 8px;border-radius:6px;font-weight:600;';
            idBadge.textContent = this.zoneData.hostDeskId || '';
            header.appendChild(title);
            header.appendChild(idBadge);
            wrap.appendChild(header);

            const locRow = document.createElement('div');
            locRow.style.cssText = 'display:flex;gap:6px;align-items:center;flex-wrap:wrap;margin-bottom:8px;';
            const locIn = document.createElement('input');
            locIn.type = 'text';
            locIn.value = this.zoneData.locationTag || '';
            locIn.placeholder = 'Location Tag (e.g. Office-2F-Lab)';
            locIn.style.cssText = 'padding:3px 8px;border:1px solid #cbd5e1;border-radius:6px;font-size:12px;flex:1;min-width:150px;';
            const trustSel = document.createElement('select');
            trustSel.style.cssText = 'padding:3px 6px;border:1px solid #cbd5e1;border-radius:6px;font-size:12px;background:#fff;';
            for (const g of ['Personal', 'Team', 'Public-Hidden']) {
                const opt = document.createElement('option');
                opt.value = g;
                opt.textContent = g;
                if ((this.zoneData.trustGroup || 'Personal') === g) opt.selected = true;
                trustSel.appendChild(opt);
            }
            const saveBtn = document.createElement('button');
            saveBtn.type = 'button';
            saveBtn.textContent = 'Save Zone';
            saveBtn.style.cssText = 'padding:3px 10px;border:1px solid #0284c7;background:#0284c7;color:#fff;border-radius:6px;font-size:12px;cursor:pointer;';
            saveBtn.addEventListener('click', () => {
                saveBtn.disabled = true;
                this.updateLocationTag(locIn.value, trustSel.value)
                    .then(() => this.renderZonePanel(containerEl, onSelectDeskId))
                    .finally(() => { saveBtn.disabled = false; });
            });
            locRow.appendChild(locIn);
            locRow.appendChild(trustSel);
            locRow.appendChild(saveBtn);
            wrap.appendChild(locRow);

            if (this.zoneData.deviceTypes) {
                const filterBar = document.createElement('div');
                filterBar.style.cssText = 'display:flex;gap:4px;flex-wrap:wrap;margin-bottom:8px;';
                const addFilterBtn = (code, label) => {
                    const btn = document.createElement('button');
                    btn.type = 'button';
                    const active = this.activeFilterType === code;
                    btn.style.cssText = `padding:2px 7px;border-radius:999px;font-size:11px;border:1px solid ${active ? '#0284c7' : '#cbd5e1'};background:${active ? '#e0f2fe' : '#fff'};color:${active ? '#0369a1' : '#334155'};cursor:pointer;`;
                    btn.textContent = label;
                    btn.addEventListener('click', () => {
                        this.activeFilterType = code;
                        this.refresh().then(() => this.renderZonePanel(containerEl, onSelectDeskId));
                    });
                    filterBar.appendChild(btn);
                };
                addFilterBtn('', 'All');
                for (const [c, meta] of Object.entries(this.zoneData.deviceTypes)) {
                    addFilterBtn(c, `${meta.icon} ${meta.label}`);
                }
                wrap.appendChild(filterBar);
            }

            const peers = (this.peersData && Array.isArray(this.peersData.sameWifi)) ? this.peersData.sameWifi : [];
            const list = document.createElement('div');
            list.style.cssText = 'display:grid;grid-template-columns:repeat(auto-fill,minmax(220px,1fr));gap:8px;';
            if (peers.length === 0) {
                const empty = document.createElement('div');
                empty.style.cssText = 'color:#64748b;font-size:12px;';
                empty.textContent = 'No other devices detected in this WiFi zone yet.';
                list.appendChild(empty);
            } else {
                for (const p of peers) {
                    const card = document.createElement('button');
                    card.type = 'button';
                    card.style.cssText = 'text-align:left;padding:8px 10px;border:1px solid #cbd5e1;border-radius:8px;background:#fff;cursor:pointer;';
                    const line1 = document.createElement('div');
                    line1.style.fontWeight = '600';
                    line1.textContent = `${p.deviceTypeIcon || '🖥️'} ${p.name || p.deskId}`;
                    const line2 = document.createElement('div');
                    line2.style.cssText = 'font-family:monospace;font-size:11px;color:#475569;';
                    line2.textContent = `${p.deskId} • ${p.deviceTypeLabel || 'Desktop'} • ${p.locationTag || ''}`;
                    card.appendChild(line1);
                    card.appendChild(line2);
                    card.addEventListener('click', () => {
                        if (typeof onSelectDeskId === 'function') onSelectDeskId(p.deskId);
                    });
                    list.appendChild(card);
                }
            }
            wrap.appendChild(list);
            containerEl.appendChild(wrap);
        }
    }

    global.WifiZoneView = WifiZoneView;
    if (typeof document !== 'undefined') {
        document.addEventListener('DOMContentLoaded', () => {
            if (!global.wifiZoneView) {
                global.wifiZoneView = new WifiZoneView();
                const mountEl = document.getElementById('jdx-same-wifi-zone-mount');
                const onSelect = (deskId) => {
                    const pIn = document.getElementById('portal-target-id-input');
                    const cIn = document.getElementById('target-id-input');
                    if (pIn) { pIn.value = deskId; pIn.dispatchEvent(new Event('input', { bubbles: true })); }
                    if (cIn) { cIn.value = deskId; cIn.dispatchEvent(new Event('input', { bubbles: true })); }
                };
                global.wifiZoneView.registerBrowserClient()
                    .then(() => global.wifiZoneView.refresh())
                    .then(() => { if (mountEl) global.wifiZoneView.renderZonePanel(mountEl, onSelect); });
            }
        });
    }
})(typeof window !== 'undefined' ? window : globalThis);
