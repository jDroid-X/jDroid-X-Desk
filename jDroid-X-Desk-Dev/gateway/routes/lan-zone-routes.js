/**
 * ==============================================================================
 * jDroid-X-Desk | Same-WiFi Zone & 10-Type Device Segregation Routes
 * OOPS MVC Controller Layer (gateway/routes/lan-zone-routes.js)
 * ==============================================================================
 */
'use strict';

const fs = require('fs');
const path = require('path');
const DeskIdentityService = require('../services/desk-identity-service');

function registerLanZoneRoutes(app, deps = {}) {
    const { readDB, writeDB, signalingService } = deps;

    app.get('/api/lan/zone', (req, res) => {
        const identity = DeskIdentityService.getHostIdentity();
        const reqIp = (req.headers['x-forwarded-for'] || req.socket.remoteAddress || '').toString().split(',')[0].trim();
        res.json({
            success: true,
            data: {
                hostDeskId: identity.deskId,
                legacyDeskId: identity.legacyDeskId,
                machineName: identity.machineName,
                deviceTypeCode: identity.deviceTypeCode,
                deviceTypeLabel: identity.deviceTypeLabel,
                deviceTypeIcon: identity.deviceTypeIcon,
                locationTag: identity.locationTag,
                trustGroup: identity.trustGroup,
                zone: identity.zone,
                clientIp: reqIp,
                deviceTypes: DeskIdentityService.DEVICE_TYPES,
                connectionTypes: DeskIdentityService.CONNECTION_TYPES,
                regionCodes: DeskIdentityService.REGION_CODES
            }
        });
    });

    app.get('/api/lan/peers', (req, res) => {
        const identity = DeskIdentityService.getHostIdentity();
        const filterType = (req.query.deviceTypeCode || '').trim();
        const filterZone = (req.query.zoneId || '').trim();
        const filterTrust = (req.query.trustGroup || '').trim();

        const seen = new Map();
        if (signalingService && typeof signalingService.getActiveDirectory === 'function') {
            for (const node of signalingService.getActiveDirectory()) {
                if (!node || !node.deskId) continue;
                const key = DeskIdentityService.normalizeId(node.deskId);
                if (!seen.has(key)) seen.set(key, { ...node, source: 'signaling' });
            }
        }

        if (typeof readDB === 'function') {
            try {
                const db = readDB();
                const devices = Array.isArray(db.devices) ? db.devices : [];
                for (const d of devices) {
                    const id = d.remoteId || d.id;
                    if (!id) continue;
                    const key = DeskIdentityService.normalizeId(id);
                    if (!seen.has(key)) {
                        seen.set(key, {
                            deskId: id,
                            legacyDeskId: d.legacyDeskId || '',
                            name: d.name || id,
                            localIp: d.ip || '127.0.0.1',
                            publicIp: d.publicIp || d.ip || '127.0.0.1',
                            deviceTypeCode: d.deviceTypeCode || '01',
                            deviceTypeLabel: d.deviceTypeLabel || (DeskIdentityService.DEVICE_TYPES[d.deviceTypeCode || '01'] || {}).label || 'Desktop',
                            deviceTypeIcon: (DeskIdentityService.DEVICE_TYPES[d.deviceTypeCode || '01'] || {}).icon || '🖥️',
                            connectionCode: d.connectionCode || '1',
                            connectionLabel: d.connectionLabel || 'WiFi LAN',
                            zoneId: d.zoneId || identity.zone.zoneId,
                            ssid: d.ssid || identity.zone.ssid,
                            locationTag: d.locationTag || d.group || 'Default Zone',
                            trustGroup: d.trustGroup || 'Personal',
                            status: d.status || 'ONLINE',
                            os: d.os || 'Windows',
                            source: 'registry'
                        });
                    }
                }
            } catch (_) {}
        }

        let peers = Array.from(seen.values()).filter(p => !DeskIdentityService.isSelfId(p.deskId, identity.deskId, identity.legacyDeskId));
        if (req.query.includeHidden !== 'true') {
            peers = peers.filter(p => p.trustGroup !== 'Public-Hidden' || (filterTrust && p.trustGroup === filterTrust));
        }
        if (filterType) peers = peers.filter(p => p.deviceTypeCode === filterType);
        if (filterZone) peers = peers.filter(p => p.zoneId === filterZone);
        if (filterTrust) peers = peers.filter(p => p.trustGroup === filterTrust);

        const sameWifi = peers.filter(p => p.zoneId === identity.zone.zoneId || (p.subnet && p.subnet === identity.zone.subnet));
        const otherZones = peers.filter(p => p.zoneId !== identity.zone.zoneId && (!p.subnet || p.subnet !== identity.zone.subnet));

        res.json({
            success: true,
            hostZoneId: identity.zone.zoneId,
            hostSsid: identity.zone.ssid,
            counts: { total: peers.length, sameWifi: sameWifi.length, otherZones: otherZones.length },
            sameWifi,
            otherZones,
            peers
        });
    });

    app.post('/api/lan/zone/register', (req, res) => {
        const body = req.body || {};
        if (!body.deskId || !DeskIdentityService.isValidDeskId(body.deskId)) {
            return res.status(400).json({ success: false, error: 'Valid JDX-###-###-###-### or 9-digit deskId is required.' });
        }
        const identity = DeskIdentityService.getHostIdentity();
        const clientIp = (req.headers['x-forwarded-for'] || req.socket.remoteAddress || '').toString().split(',')[0].trim();
        const payload = {
            ...body,
            localIp: body.localIp || clientIp || '127.0.0.1',
            publicIp: body.publicIp || clientIp || '127.0.0.1',
            zoneId: body.zoneId || identity.zone.zoneId,
            ssid: body.ssid || identity.zone.ssid,
            subnet: body.subnet || identity.zone.subnet
        };
        if (signalingService && typeof signalingService.registerPresence === 'function') {
            const result = signalingService.registerPresence(payload);
            return res.status(result.success ? 200 : 400).json(result);
        }
        return res.json({ success: true, deskId: payload.deskId, zoneId: payload.zoneId });
    });

    const ALLOWED_TRUST_GROUPS = new Set(['Personal', 'Work', 'Family', 'Public-Hidden']);

    app.put('/api/lan/location', (req, res) => {
        const { locationTag, deviceTypeCode, trustGroup } = req.body || {};
        if (trustGroup !== undefined && !ALLOWED_TRUST_GROUPS.has(String(trustGroup).trim())) {
            return res.status(400).json({ success: false, error: 'Invalid trustGroup. Allowed: Personal, Work, Family, Public-Hidden.' });
        }
        const idPath = DeskIdentityService.getIdentityFilePath();
        let current = {};
        try {
            if (fs.existsSync(idPath)) current = JSON.parse(fs.readFileSync(idPath, 'utf8'));
        } catch (_) {}
        if (!current.machineName) current.machineName = require('os').hostname();
        if (locationTag !== undefined) current.locationTag = String(locationTag).trim().slice(0, 64);
        if (deviceTypeCode && DeskIdentityService.DEVICE_TYPES[deviceTypeCode]) current.deviceTypeCode = deviceTypeCode;
        if (trustGroup !== undefined) current.trustGroup = String(trustGroup).trim();
        current.updatedAt = new Date().toISOString();
        try {
            const tmpPath = `${idPath}.tmp`;
            fs.writeFileSync(tmpPath, JSON.stringify(current, null, 2));
            fs.renameSync(tmpPath, idPath);
        } catch (err) {
            return res.status(500).json({ success: false, error: err.message });
        }
        res.json({ success: true, data: DeskIdentityService.getHostIdentity() });
    });
}

module.exports = { registerLanZoneRoutes };
