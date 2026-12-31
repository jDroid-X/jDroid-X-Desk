/**
 * ==============================================================================
 * jDroid-X-Desk | Shared 12-Digit JDX DeskID Codec & Same-WiFi Zone Model
 * OOPS MVC Model Layer (models/desk-identity-codec.js) — SSOT for Web, Mini & Desk
 * ==============================================================================
 */
(function (global) {
    'use strict';

    const DEVICE_TYPES = Object.freeze({
        '01': { code: '01', tag: 'DESK', label: 'Desktop', icon: '🖥️' },
        '02': { code: '02', tag: 'LPTP', label: 'Laptop', icon: '💻' },
        '03': { code: '03', tag: 'MOBL', label: 'Mobile', icon: '📱' },
        '04': { code: '04', tag: 'TABL', label: 'Tablet', icon: '📲' },
        '05': { code: '05', tag: 'SMTV', label: 'Smart TV / Display', icon: '📺' },
        '06': { code: '06', tag: 'SRVR', label: 'Server / VM', icon: '🗄️' },
        '07': { code: '07', tag: 'SBCI', label: 'SBC / IoT', icon: '🔌' },
        '08': { code: '08', tag: 'KISK', label: 'Kiosk / POS', icon: '🏧' },
        '09': { code: '09', tag: 'BRWS', label: 'Browser / PWA', icon: '🌐' },
        '10': { code: '10', tag: 'OTHR', label: 'Other', icon: '📦' }
    });

    const REGION_CODES = Object.freeze({
        '1': 'APAC-South (IN)', '2': 'APAC-East', '3': 'Europe (EU)',
        '4': 'North America (NA)', '5': 'South America (SA)', '6': 'MEA',
        '7': 'Oceania', '8': 'Private LAN', '9': 'Global'
    });

    const CONNECTION_TYPES = Object.freeze({
        '1': 'WiFi LAN', '2': 'Ethernet LAN', '3': 'Cellular 4G/5G',
        '4': 'Hybrid LAN+Tunnel', '5': 'VPN / Mesh', '6': 'Cloud Relay', '9': 'Unknown'
    });

    const OS_CODES = Object.freeze({
        '1': 'Windows', '2': 'macOS', '3': 'Linux', '4': 'Android',
        '5': 'iOS/iPadOS', '6': 'Web/PWA', '7': 'ChromeOS', '9': 'Other'
    });

    const TIER_CODES = Object.freeze({ '1': 'Web', '2': 'Mini', '3': 'Desk' });

    class DeskIdentityCodec {
        static computeCheckDigit(digits11) {
            if (!digits11 || digits11.length !== 11 || !/^\d{11}$/.test(digits11)) return '0';
            const weights = [3, 1, 7, 3, 1, 7, 3, 1, 7, 3, 1];
            let sum = 0;
            for (let i = 0; i < 11; i++) sum += parseInt(digits11[i], 10) * weights[i];
            return String((10 - (sum % 10)) % 10);
        }

        static normalizeId(rawId) {
            if (!rawId || typeof rawId !== 'string') return '';
            const t = rawId.trim();
            if (t.includes('.')) return t;
            return t.replace(/[^\d]/g, '');
        }

        static formatId(rawId) {
            if (!rawId || typeof rawId !== 'string') return '';
            const t = rawId.trim();
            if (t.includes('.')) return t;
            const clean = DeskIdentityCodec.normalizeId(t);
            if (clean.length === 12) {
                return `JDX-${clean.slice(0, 3)}-${clean.slice(3, 6)}-${clean.slice(6, 9)}-${clean.slice(9, 12)}`;
            }
            if (clean.length === 9) {
                return `JDX-${clean.slice(0, 3)}-${clean.slice(3, 6)}-${clean.slice(6, 9)}`;
            }
            return t;
        }

        static formatInput(rawInput) {
            if (!rawInput || typeof rawInput !== 'string') return '';
            const trimmed = rawInput.trim();
            if (!trimmed) return '';
            const upper = trimmed.toUpperCase();
            if (trimmed.includes('.') || trimmed.includes(':') || trimmed.includes('/') || upper.startsWith('HTTP') || upper.includes('LOCALHOST')) {
                return trimmed;
            }
            // Only auto-prefix JDX- when the user is entering digits or a JDX/JXD prefix;
            // preserve non-JDX letters so hostnames like "localhost" or "pc1" are not wiped out mid-typing.
            const startsLikeJdxOrDigits = /^(\d|J(D|DX|X|XD)?([-\s\d]|$))/i.test(upper);
            if (!startsLikeJdxOrDigits) {
                return trimmed;
            }
            const digits = upper.replace(/\D/g, '').slice(0, 12);
            if (!digits.length) {
                return /^J(D|DX|X|XD)?$/i.test(upper.replace(/[-\s]/g, '')) ? upper : '';
            }
            const groups = [];
            for (let i = 0; i < digits.length; i += 3) {
                groups.push(digits.slice(i, i + 3));
            }
            return `JDX-${groups.join('-')}`;
        }

        static isValidDeskId(rawId) {
            if (!rawId || typeof rawId !== 'string') return false;
            const t = rawId.trim();
            if (t.includes('.')) return true;
            const clean = DeskIdentityCodec.normalizeId(t);
            if (clean.length === 9) return true;
            if (clean.length === 12) return DeskIdentityCodec.computeCheckDigit(clean.slice(0, 11)) === clean[11];
            return false;
        }

        static decode(rawId) {
            const clean = DeskIdentityCodec.normalizeId(rawId);
            if (clean.length !== 12) return null;
            const devMeta = DEVICE_TYPES[clean.slice(1, 3)] || DEVICE_TYPES['10'];
            return {
                formatted: DeskIdentityCodec.formatId(clean),
                clean,
                validChecksum: DeskIdentityCodec.computeCheckDigit(clean.slice(0, 11)) === clean[11],
                regionCode: clean[0],
                regionLabel: REGION_CODES[clean[0]] || 'Global',
                deviceTypeCode: clean.slice(1, 3),
                deviceTypeTag: devMeta.tag,
                deviceTypeLabel: devMeta.label,
                deviceTypeIcon: devMeta.icon,
                connectionCode: clean[3],
                connectionLabel: CONNECTION_TYPES[clean[3]] || 'Unknown',
                osCode: clean[4],
                osLabel: OS_CODES[clean[4]] || 'Other',
                tierCode: clean[5],
                tierLabel: TIER_CODES[clean[5]] || 'Web',
                deviceSerial: clean.slice(6, 11)
            };
        }

        static detectBrowserDeviceProfile() {
            const ua = (typeof navigator !== 'undefined' && navigator.userAgent) ? navigator.userAgent : '';
            const maxTouch = (typeof navigator !== 'undefined' && navigator.maxTouchPoints) ? navigator.maxTouchPoints : 0;
            let deviceTypeCode = '09'; // Browser/PWA default
            if (/SmartTV|SMART-TV|Tizen|Web0S|BRAVIA|Android TV/i.test(ua)) deviceTypeCode = '05';
            else if (/iPad|Tablet|PlayBook|Silk/i.test(ua) || (/Macintosh/i.test(ua) && maxTouch > 1)) deviceTypeCode = '04';
            else if (/Mobi|Android|iPhone|iPod/i.test(ua)) deviceTypeCode = '03';

            let osCode = '6'; // Web/PWA
            if (/Android/i.test(ua)) osCode = '4';
            else if (/iPhone|iPad|iPod/i.test(ua)) osCode = '5';
            else if (/Windows/i.test(ua)) osCode = '1';
            else if (/Mac OS X/i.test(ua)) osCode = '2';
            else if (/CrOS/i.test(ua)) osCode = '7';
            else if (/Linux/i.test(ua)) osCode = '3';

            let regionCode = '9';
            try {
                const tz = Intl.DateTimeFormat().resolvedOptions().timeZone || '';
                if (/Kolkata|Calcutta|Asia\/Dhaka|Asia\/Colombo|Asia\/Karachi/i.test(tz)) regionCode = '1';
                else if (/Asia\//i.test(tz)) regionCode = '2';
                else if (/Europe\//i.test(tz)) regionCode = '3';
                else if (/America\/(New_York|Chicago|Denver|Los_Angeles|Toronto|Vancouver)/i.test(tz)) regionCode = '4';
            } catch (_) {}

            return { deviceTypeCode, osCode, regionCode, tierCode: '1', connectionCode: '1' };
        }

        static getOrCreateBrowserIdentity() {
            const KEY = 'jdx_device_identity_v2';
            try {
                const saved = localStorage.getItem(KEY);
                if (saved) {
                    const parsed = JSON.parse(saved);
                    if (parsed && DeskIdentityCodec.isValidDeskId(parsed.deskId)) return parsed;
                }
            } catch (_) {}

            const prof = DeskIdentityCodec.detectBrowserDeviceProfile();
            const rand5 = String(10000 + Math.floor((crypto.getRandomValues ? crypto.getRandomValues(new Uint32Array(1))[0] : Math.random() * 90000) % 90000));
            const digits11 = `${prof.regionCode}${prof.deviceTypeCode}${prof.connectionCode}${prof.osCode}${prof.tierCode}${rand5}`;
            const deskId = DeskIdentityCodec.formatId(digits11 + DeskIdentityCodec.computeCheckDigit(digits11));
            const identity = {
                deskId,
                deviceTypeCode: prof.deviceTypeCode,
                locationTag: 'Web-Zone',
                trustGroup: 'Personal',
                createdAt: new Date().toISOString()
            };
            try { localStorage.setItem(KEY, JSON.stringify(identity)); } catch (_) {}
            return identity;
        }
    }

    DeskIdentityCodec.DEVICE_TYPES = DEVICE_TYPES;
    DeskIdentityCodec.REGION_CODES = REGION_CODES;
    DeskIdentityCodec.CONNECTION_TYPES = CONNECTION_TYPES;
    DeskIdentityCodec.OS_CODES = OS_CODES;
    DeskIdentityCodec.TIER_CODES = TIER_CODES;

    global.DeskIdentityCodec = DeskIdentityCodec;
    if (typeof module !== 'undefined' && module.exports) module.exports = DeskIdentityCodec;
})(typeof window !== 'undefined' ? window : globalThis);
