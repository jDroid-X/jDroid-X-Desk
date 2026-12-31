/**
 * ==============================================================================
 * [Variables]            : IDENTITY_FILE_PATH, _cachedZone
 * [Constants]            : JDX_PREFIX, DEVICE_TYPES, REGION_CODES, CONNECTION_TYPES, OS_CODES, TIER_CODES, MIN_9_DIGIT, SPAN_9_DIGIT
 * [Dependencies]         : fs, path, os, crypto, child_process
 * [Integration Points]   : controllers/server-controller.js, services/jdroid-x-signaling-service.js, routes/lan-zone-routes.js
 * [Hardcode to Valuebase]: Reads local_desk_identity.json SSOT; deterministic SHA-256 + weighted mod-10 check digit
 * [Optimized Performance]: O(1) regex normalization and formatting; 15s cached WiFi/Gateway zone probe
 * ==============================================================================
 */
'use strict';

const fs = require('fs');
const path = require('path');
const os = require('os');
const crypto = require('crypto');
const { execSync } = require('child_process');

const IDENTITY_CANDIDATES = [
    path.join(process.cwd(), 'local_desk_identity.json'),
    path.join(__dirname, '..', '..', 'local_desk_identity.json'),
    process.env.LOCALAPPDATA ? path.join(process.env.LOCALAPPDATA, 'jDroid-X-Desk', 'local_desk_identity.json') : '',
    process.env.LOCALAPPDATA ? path.join(process.env.LOCALAPPDATA, 'Programs', 'jDroid-X-Desk', 'local_desk_identity.json') : '',
    path.join(__dirname, '..', 'local_desk_identity.json')
].filter(Boolean);
const IDENTITY_FILE_PATH = IDENTITY_CANDIDATES.find(p => fs.existsSync(p)) || IDENTITY_CANDIDATES[1];

const MIN_9_DIGIT = 100000000;
const SPAN_9_DIGIT = 900000000;
const JDX_PREFIX = 'JDX-';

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
    '1': 'APAC-South (IN)',
    '2': 'APAC-East',
    '3': 'Europe (EU)',
    '4': 'North America (NA)',
    '5': 'South America (SA)',
    '6': 'MEA',
    '7': 'Oceania',
    '8': 'Private LAN',
    '9': 'Global'
});

const CONNECTION_TYPES = Object.freeze({
    '1': 'WiFi LAN',
    '2': 'Ethernet LAN',
    '3': 'Cellular 4G/5G',
    '4': 'Hybrid LAN+Tunnel',
    '5': 'VPN / Mesh',
    '6': 'Cloud Relay',
    '9': 'Unknown'
});

const OS_CODES = Object.freeze({
    '1': 'Windows',
    '2': 'macOS',
    '3': 'Linux',
    '4': 'Android',
    '5': 'iOS/iPadOS',
    '6': 'Web/PWA',
    '7': 'ChromeOS',
    '9': 'Other'
});

const TIER_CODES = Object.freeze({
    '1': 'Web',
    '2': 'Mini',
    '3': 'Desk'
});

let _cachedZone = null;
let _cachedZoneAt = 0;

class DeskIdentityService {
    static getIdentityFilePath() {
        return IDENTITY_CANDIDATES.find(p => fs.existsSync(p)) || IDENTITY_FILE_PATH;
    }

    static computeCheckDigit(digits11) {
        if (!digits11 || digits11.length !== 11 || !/^\d{11}$/.test(digits11)) return '0';
        const weights = [3, 1, 7, 3, 1, 7, 3, 1, 7, 3, 1];
        let sum = 0;
        for (let i = 0; i < 11; i++) {
            sum += parseInt(digits11[i], 10) * weights[i];
        }
        return String((10 - (sum % 10)) % 10);
    }

    static normalizeId(rawId) {
        if (!rawId || typeof rawId !== 'string') return '';
        const trimmed = rawId.trim();
        if (trimmed.includes('.')) return trimmed; // Direct IP/host endpoint
        return trimmed.replace(/[^\d]/g, '');
    }

    static formatId(rawId) {
        if (!rawId || typeof rawId !== 'string') return '';
        const trimmed = rawId.trim();
        if (trimmed.includes('.')) return trimmed;
        const clean = DeskIdentityService.normalizeId(trimmed);
        if (clean.length === 12) {
            return `${JDX_PREFIX}${clean.slice(0, 3)}-${clean.slice(3, 6)}-${clean.slice(6, 9)}-${clean.slice(9, 12)}`;
        }
        if (clean.length === 9) {
            return `${JDX_PREFIX}${clean.slice(0, 3)}-${clean.slice(3, 6)}-${clean.slice(6, 9)}`;
        }
        return trimmed;
    }

    static isValidDeskId(rawId) {
        if (!rawId || typeof rawId !== 'string') return false;
        const trimmed = rawId.trim();
        if (trimmed.includes('.')) return true;
        const clean = DeskIdentityService.normalizeId(trimmed);
        if (clean.length === 9) return true;
        if (clean.length === 12) {
            return DeskIdentityService.computeCheckDigit(clean.slice(0, 11)) === clean[11];
        }
        return false;
    }

    static decodeJdxId(rawId) {
        const clean = DeskIdentityService.normalizeId(rawId);
        if (clean.length !== 12) return null;
        const checkOk = DeskIdentityService.computeCheckDigit(clean.slice(0, 11)) === clean[11];
        const regionCode = clean[0];
        const deviceTypeCode = clean.slice(1, 3);
        const connCode = clean[3];
        const osCode = clean[4];
        const tierCode = clean[5];
        const deviceSerial = clean.slice(6, 11);
        const devMeta = DEVICE_TYPES[deviceTypeCode] || DEVICE_TYPES['10'];
        return {
            formatted: DeskIdentityService.formatId(clean),
            clean,
            validChecksum: checkOk,
            regionCode,
            regionLabel: REGION_CODES[regionCode] || 'Global',
            deviceTypeCode,
            deviceTypeTag: devMeta.tag,
            deviceTypeLabel: devMeta.label,
            deviceTypeIcon: devMeta.icon,
            connectionCode: connCode,
            connectionLabel: CONNECTION_TYPES[connCode] || 'Unknown',
            osCode,
            osLabel: OS_CODES[osCode] || 'Other',
            tierCode,
            tierLabel: TIER_CODES[tierCode] || 'Desk',
            deviceSerial
        };
    }

    static isSelfId(targetId, hostId, legacyHostId = '') {
        const cTarget = DeskIdentityService.normalizeId(targetId);
        if (!cTarget) return false;
        const cHost = DeskIdentityService.normalizeId(hostId);
        const cLegacy = DeskIdentityService.normalizeId(legacyHostId);
        return (cHost && cTarget.toLowerCase() === cHost.toLowerCase()) ||
               (cLegacy && cTarget.toLowerCase() === cLegacy.toLowerCase());
    }

    static detectOsCode() {
        const p = os.platform();
        if (p === 'win32') return '1';
        if (p === 'darwin') return '2';
        if (p === 'linux') return '3';
        return '9';
    }

    static detectRegionCode() {
        try {
            const tz = Intl.DateTimeFormat().resolvedOptions().timeZone || '';
            if (/Kolkata|Calcutta|Asia\/Dhaka|Asia\/Colombo|Asia\/Karachi/i.test(tz)) return '1';
            if (/Asia\//i.test(tz)) return '2';
            if (/Europe\//i.test(tz)) return '3';
            if (/America\/(New_York|Chicago|Denver|Los_Angeles|Toronto|Vancouver)/i.test(tz)) return '4';
            if (/America\//i.test(tz)) return '5';
            if (/Africa\//i.test(tz)) return '6';
            if (/Australia\/|Pacific\//i.test(tz)) return '7';
        } catch (_) {}
        return '9';
    }

    static detectDeviceTypeCode(overrideCode) {
        if (overrideCode && DEVICE_TYPES[overrideCode]) return overrideCode;
        const host = os.hostname().toUpperCase();
        if (/SRV|SERVER|CLOUD|DOCKER|VM/i.test(host)) return '06';
        if (/RPI|RASPBERRY|JETSON|SBC|PI/i.test(host)) return '07';
        if (/KIOSK|POS/i.test(host)) return '08';
        if (/TV|DISPLAY/i.test(host)) return '05';
        if (os.platform() === 'win32') {
            try {
                const out = execSync('powershell -NoProfile -Command "(Get-CimInstance Win32_Battery -ErrorAction SilentlyContinue | Measure-Object).Count"', { timeout: 1200, encoding: 'utf8' }).trim();
                if (parseInt(out, 10) > 0) return '02'; // Laptop (has battery)
            } catch (_) {}
        }
        return '01'; // Desktop default
    }

    static getNetworkZoneInfo(forceRefresh = false) {
        const now = Date.now();
        if (!forceRefresh && _cachedZone && (now - _cachedZoneAt) < 15000) {
            return _cachedZone;
        }
        let localIp = '127.0.0.1';
        let subnet = '127.0.0.0/8';
        let mac = '';
        let connectionCode = '2'; // Ethernet default
        let ssid = '';
        let bssid = '';
        let gatewayIp = '';
        let gatewayMac = '';

        try {
            const ifaces = os.networkInterfaces();
            for (const [name, addrs] of Object.entries(ifaces)) {
                if (!Array.isArray(addrs)) continue;
                const lowName = name.toLowerCase();
                if (/virtual|vmware|vbox|hyper-v|wsl|tailscale|loopback/i.test(lowName)) continue;
                for (const a of addrs) {
                    if (a.family === 'IPv4' && !a.internal && !a.address.startsWith('169.254.')) {
                        localIp = a.address;
                        mac = a.mac || '';
                        const parts = localIp.split('.');
                        if (parts.length === 4) subnet = `${parts[0]}.${parts[1]}.${parts[2]}.0/24`;
                        if (/wi-?fi|wlan|wireless/i.test(lowName)) connectionCode = '1';
                        break;
                    }
                }
                if (localIp !== '127.0.0.1') break;
            }
        } catch (_) {}

        if (os.platform() === 'win32') {
            try {
                const wlanOut = execSync('netsh wlan show interfaces', { timeout: 1200, encoding: 'utf8' });
                const ssidMatch = wlanOut.match(/^\s*SSID\s*:\s*(.+)$/m);
                const bssidMatch = wlanOut.match(/^\s*(?:AP\s*)?BSSID\s*:\s*([0-9a-fA-F:.-]+)/m);
                if (ssidMatch && ssidMatch[1]) {
                    ssid = ssidMatch[1].trim();
                    connectionCode = '1';
                }
                if (bssidMatch && bssidMatch[1]) bssid = bssidMatch[1].trim().toLowerCase();
            } catch (_) {}

            try {
                let gwIp = subnet.replace(/0\/24$/, '1');
                try {
                    const routeOut = execSync('route print 0.0.0.0', { timeout: 1000, encoding: 'utf8' });
                    const rMatch = routeOut.match(/0\.0\.0\.0\s+0\.0\.0\.0\s+(\d+\.\d+\.\d+\.\d+)/);
                    if (rMatch && rMatch[1]) gwIp = rMatch[1].trim();
                } catch (_) {}
                const arpOut = execSync('arp -a', { timeout: 1000, encoding: 'utf8' });
                const gwRegex = new RegExp(`^\\s*${gwIp.replace(/\./g, '\\.')}\\s+([0-9a-fA-F-]{17})`, 'm');
                const m = arpOut.match(gwRegex);
                if (m && m[1]) {
                    gatewayIp = gwIp;
                    gatewayMac = m[1].toLowerCase();
                }
            } catch (_) {}
        }

        const zoneRaw = [ssid || '', bssid || '', gatewayMac || '', subnet].filter(Boolean).join('|');
        const zoneId = 'ZONE-' + crypto.createHash('sha256').update(zoneRaw || subnet).digest('hex').slice(0, 8).toUpperCase();

        _cachedZone = {
            zoneId,
            ssid: ssid || (connectionCode === '1' ? 'WiFi-LAN' : 'Wired-LAN'),
            bssidHash: bssid ? crypto.createHash('sha256').update(bssid).digest('hex').slice(0, 10) : '',
            gatewayMacHash: gatewayMac ? crypto.createHash('sha256').update(gatewayMac).digest('hex').slice(0, 10) : '',
            gatewayIp,
            subnet,
            localIp,
            mac,
            connectionCode,
            connectionLabel: CONNECTION_TYPES[connectionCode] || 'Unknown'
        };
        _cachedZoneAt = now;
        return _cachedZone;
    }

    static generateDeterministicFallbackId() {
        const seed = `${os.hostname().toUpperCase()}_${os.platform()}_${os.cpus().length}`;
        const hash = crypto.createHash('sha256').update(seed).digest();
        const num = hash.readUInt32LE(0);
        const id9 = MIN_9_DIGIT + (num % SPAN_9_DIGIT);
        return DeskIdentityService.formatId(String(id9));
    }

    static generateStructuredJdxId(options = {}) {
        const region = options.regionCode || DeskIdentityService.detectRegionCode();
        const devType = DeskIdentityService.detectDeviceTypeCode(options.deviceTypeCode);
        const zone = options.zone || DeskIdentityService.getNetworkZoneInfo();
        const conn = options.connectionCode || zone.connectionCode || '1';
        const osCode = options.osCode || DeskIdentityService.detectOsCode();
        const tierCode = options.tierCode || '3'; // Desk master default

        const seed = `${os.hostname().toUpperCase()}_${zone.mac || ''}_${os.platform()}_${os.cpus().length}_JDX12`;
        const hash = crypto.createHash('sha256').update(seed).digest();
        const serial5 = String(10000 + (hash.readUInt32LE(0) % 90000));
        const digits11 = `${region}${devType}${conn}${osCode}${tierCode}${serial5}`;
        const check = DeskIdentityService.computeCheckDigit(digits11);
        return DeskIdentityService.formatId(digits11 + check);
    }

    static getHostIdentity() {
        const currentHost = os.hostname();
        let deskId = '';
        let legacyDeskId = '';
        let passcode = '';
        let deviceTypeCode = '';
        let locationTag = '';
        let trustGroup = 'Personal';

        const resolvedIdentityPath = IDENTITY_CANDIDATES.find(p => fs.existsSync(p)) || IDENTITY_FILE_PATH;
        if (fs.existsSync(resolvedIdentityPath)) {
            try {
                const raw = JSON.parse(fs.readFileSync(resolvedIdentityPath, 'utf8'));
                if (raw && (!raw.machineName || raw.machineName.toLowerCase() === currentHost.toLowerCase())) {
                    if (raw.deskId) {
                        const formatted = DeskIdentityService.formatId(raw.deskId);
                        const norm = DeskIdentityService.normalizeId(formatted);
                        if (norm.length === 12 && DeskIdentityService.isValidDeskId(formatted)) {
                            deskId = formatted;
                        } else if (norm.length === 9) {
                            legacyDeskId = formatted;
                        }
                    }
                    if (raw.legacyDeskId) legacyDeskId = DeskIdentityService.formatId(raw.legacyDeskId);
                    if (raw.passcode) passcode = String(raw.passcode).trim();
                    if (raw.deviceTypeCode && DEVICE_TYPES[raw.deviceTypeCode]) deviceTypeCode = raw.deviceTypeCode;
                    if (raw.locationTag) locationTag = String(raw.locationTag).trim();
                    if (raw.trustGroup) trustGroup = String(raw.trustGroup).trim();
                }
            } catch (_) {}
        }

        const zone = DeskIdentityService.getNetworkZoneInfo();
        if (!legacyDeskId) {
            legacyDeskId = DeskIdentityService.generateDeterministicFallbackId();
        }
        if (!deskId) {
            deskId = DeskIdentityService.generateStructuredJdxId({ deviceTypeCode, zone });
        }
        if (!passcode) {
            const pHash = crypto.createHash('sha256').update(`${currentHost.toUpperCase()}_JDX_PASS_V2`).digest();
            const pNum = 100000 + (pHash.readUInt32LE(0) % 900000);
            const ps = String(pNum);
            passcode = `${ps.slice(0, 3)}-${ps.slice(3, 6)}`;
        }

        const decoded = DeskIdentityService.decodeJdxId(deskId);
        return {
            deskId,
            cleanDeskId: DeskIdentityService.normalizeId(deskId),
            legacyDeskId,
            cleanLegacyDeskId: DeskIdentityService.normalizeId(legacyDeskId),
            passcode,
            machineName: currentHost,
            deviceTypeCode: decoded ? decoded.deviceTypeCode : (deviceTypeCode || '01'),
            deviceTypeLabel: decoded ? decoded.deviceTypeLabel : 'Desktop',
            deviceTypeIcon: decoded ? decoded.deviceTypeIcon : '🖥️',
            locationTag: locationTag || zone.ssid || 'Default Zone',
            trustGroup,
            zone,
            decoded
        };
    }
}

DeskIdentityService.DEVICE_TYPES = DEVICE_TYPES;
DeskIdentityService.REGION_CODES = REGION_CODES;
DeskIdentityService.CONNECTION_TYPES = CONNECTION_TYPES;
DeskIdentityService.OS_CODES = OS_CODES;
DeskIdentityService.TIER_CODES = TIER_CODES;

module.exports = DeskIdentityService;
