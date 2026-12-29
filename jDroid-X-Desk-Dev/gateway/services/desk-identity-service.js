/**
 * ==============================================================================
 * [Variables]            : IDENTITY_FILE_PATH
 * [Constants]            : MIN_9_DIGIT, SPAN_9_DIGIT
 * [Dependencies]         : fs, path, os, crypto
 * [Integration Points]   : controllers/server-controller.js, services/jdroid-x-signaling-service.js
 * [Hardcode to Valuebase]: Reads local_desk_identity.json SSOT; deterministic SHA-256 fallback
 * [Optimized Performance]: O(1) regex normalization and formatting; zero hardcoded fallback IDs
 * ==============================================================================
 */
'use strict';

const fs = require('fs');
const path = require('path');
const os = require('os');
const crypto = require('crypto');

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

class DeskIdentityService {
    static normalizeId(rawId) {
        if (!rawId || typeof rawId !== 'string') return '';
        const trimmed = rawId.trim();
        if (trimmed.includes('.')) return trimmed; // Direct IP/host endpoint
        return trimmed.replace(/[^\d]/g, '');
    }

    static formatId(rawId) {
        const clean = DeskIdentityService.normalizeId(rawId);
        if (clean.length === 9 && !clean.includes('.')) {
            return `${clean.slice(0, 3)}-${clean.slice(3, 6)}-${clean.slice(6, 9)}`;
        }
        return rawId ? String(rawId).trim() : '';
    }

    static isValidDeskId(rawId) {
        if (!rawId || typeof rawId !== 'string') return false;
        const trimmed = rawId.trim();
        if (trimmed.includes('.')) return true;
        return DeskIdentityService.normalizeId(trimmed).length === 9;
    }

    static isSelfId(targetId, hostId) {
        const cTarget = DeskIdentityService.normalizeId(targetId);
        const cHost = DeskIdentityService.normalizeId(hostId);
        return cTarget.length > 0 && cTarget.toLowerCase() === cHost.toLowerCase();
    }

    static generateDeterministicFallbackId() {
        const seed = `${os.hostname().toUpperCase()}_${os.platform()}_${os.cpus().length}`;
        const hash = crypto.createHash('sha256').update(seed).digest();
        const num = hash.readUInt32LE(0);
        const id9 = MIN_9_DIGIT + (num % SPAN_9_DIGIT);
        return DeskIdentityService.formatId(String(id9));
    }

    static getHostIdentity() {
        const currentHost = os.hostname();
        let deskId = '';
        let passcode = '';

        const resolvedIdentityPath = IDENTITY_CANDIDATES.find(p => fs.existsSync(p)) || IDENTITY_FILE_PATH;
        if (fs.existsSync(resolvedIdentityPath)) {
            try {
                const raw = JSON.parse(fs.readFileSync(resolvedIdentityPath, 'utf8'));
                if (raw && (!raw.machineName || raw.machineName.toLowerCase() === currentHost.toLowerCase())) {
                    if (raw.deskId) deskId = DeskIdentityService.formatId(raw.deskId);
                    if (raw.passcode) passcode = String(raw.passcode).trim();
                }
            } catch (_) {}
        }

        if (!DeskIdentityService.isValidDeskId(deskId)) {
            deskId = DeskIdentityService.generateDeterministicFallbackId();
        }
        if (!passcode) {
            const pHash = crypto.createHash('sha256').update(`${currentHost.toUpperCase()}_JDX_PASS_V2`).digest();
            const pNum = 100000 + (pHash.readUInt32LE(0) % 900000);
            const ps = String(pNum);
            passcode = `${ps.slice(0, 3)}-${ps.slice(3, 6)}`;
        }

        return {
            deskId,
            cleanDeskId: DeskIdentityService.normalizeId(deskId),
            passcode,
            machineName: currentHost
        };
    }
}

module.exports = DeskIdentityService;
