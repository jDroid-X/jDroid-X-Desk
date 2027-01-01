/**
 * jDroid-X-DeskBridge | Zero-Dependency RFC 6455 WebSocket Relay Hub (/ws/relay)
 * Eliminates per-frame / per-input HTTPS handshake & polling RTT over Cloudflare Tunnel.
 * Shares the canonical in-memory relay maps (relayFrames, relayInputs, relayDevices).
 */

const crypto = require('crypto');
const url = require('url');

const WS_GUID = '258EAFA5-E914-47DA-95CA-C5AB0DC85B11';
const MAX_WS_RX_BYTES = 16 * 1024 * 1024;
const MAX_WS_WRITE_BACKLOG = 4 * 1024 * 1024;

function normalizeKey(id) {
    return String(id || '').replace(/[^a-z0-9]/gi, '').toLowerCase();
}

function encodeWsFrame(opcode, payloadBuf) {
    const data = Buffer.isBuffer(payloadBuf) ? payloadBuf : Buffer.from(String(payloadBuf || ''), 'utf8');
    const len = data.length;
    let header;
    if (len < 126) {
        header = Buffer.allocUnsafe(2);
        header[0] = 0x80 | (opcode & 0x0f);
        header[1] = len;
    } else if (len < 65536) {
        header = Buffer.allocUnsafe(4);
        header[0] = 0x80 | (opcode & 0x0f);
        header[1] = 126;
        header.writeUInt16BE(len, 2);
    } else {
        header = Buffer.allocUnsafe(10);
        header[0] = 0x80 | (opcode & 0x0f);
        header[1] = 127;
        header.writeUInt32BE(0, 2);
        header.writeUInt32BE(len, 6);
    }
    return Buffer.concat([header, data]);
}

function tryDecodeWsFrame(buf) {
    if (buf.length < 2) return null;
    const byte0 = buf[0];
    const byte1 = buf[1];
    const opcode = byte0 & 0x0f;
    const masked = (byte1 & 0x80) !== 0;
    let payloadLen = byte1 & 0x7f;
    let offset = 2;

    if (payloadLen === 126) {
        if (buf.length < 4) return null;
        payloadLen = buf.readUInt16BE(2);
        offset = 4;
    } else if (payloadLen === 127) {
        if (buf.length < 10) return null;
        const hi = buf.readUInt32BE(2);
        const lo = buf.readUInt32BE(6);
        payloadLen = hi * 0x100000000 + lo;
        offset = 10;
    }

    const maskLen = masked ? 4 : 0;
    if (buf.length < offset + maskLen + payloadLen) return null;

    let payload = buf.subarray(offset + maskLen, offset + maskLen + payloadLen);
    if (masked) {
        const mask = buf.subarray(offset, offset + 4);
        const unmasked = Buffer.allocUnsafe(payloadLen);
        for (let i = 0; i < payloadLen; i++) {
            unmasked[i] = payload[i] ^ mask[i & 3];
        }
        payload = unmasked;
    }

    return {
        opcode,
        payload,
        totalLen: offset + maskLen + payloadLen
    };
}

class WsRelayHub {
    constructor({ relayFrames, relayInputs, relayDevices, securityGuard = null, readDB = null, signalingService = null }) {
        this.relayFrames = relayFrames;
        this.relayInputs = relayInputs;
        this.relayDevices = relayDevices;
        this.securityGuard = securityGuard;
        this.readDB = readDB;
        this.signalingService = signalingService;
        this.hosts = new Map();   // normId -> Set<client>
        this.viewers = new Map(); // normTargetId -> Set<client>
    }

    _addClient(map, key, client) {
        if (!key) return;
        let set = map.get(key);
        if (!set) {
            set = new Set();
            map.set(key, set);
        }
        set.add(client);
    }

    _removeClient(map, key, client) {
        const set = map.get(key);
        if (!set) return;
        set.delete(client);
        if (set.size === 0) map.delete(key);
    }

    sendText(socket, obj) {
        if (!socket || socket.destroyed || !socket.writable) return false;
        try {
            socket.write(encodeWsFrame(0x1, Buffer.from(JSON.stringify(obj), 'utf8')));
            return true;
        } catch (_) {
            return false;
        }
    }

    sendBinary(socket, buf) {
        if (!socket || socket.destroyed || !socket.writable) return false;
        try {
            socket.write(encodeWsFrame(0x2, buf));
            return true;
        } catch (_) {
            return false;
        }
    }

    attach(httpServer) {
        if (!httpServer || httpServer._jdxWsAttached) return;
        httpServer._jdxWsAttached = true;

        httpServer.on('upgrade', (req, socket) => {
            const parsed = url.parse(req.url || '', true);
            if (parsed.pathname !== '/ws/relay') {
                socket.destroy();
                return;
            }
            const key = req.headers['sec-websocket-key'];
            if (!key) {
                socket.write('HTTP/1.1 400 Bad Request\r\n\r\n');
                socket.destroy();
                return;
            }

            const q = parsed.query || {};
            const role = String(q.role || 'viewer').toLowerCase();
            const deskId = String(q.deskId || '').trim();
            const targetId = String(q.targetId || deskId || '').trim();
            const normDesk = normalizeKey(deskId);
            const normTarget = normalizeKey(targetId);

            if (this.securityGuard) {
                const db = (typeof this.readDB === 'function') ? this.readDB() : null;
                const reqLike = { headers: req.headers || {}, query: q, socket: req.socket, connection: req.connection };
                const leaseAuth = this.securityGuard.authorizeRelayRequest(reqLike, targetId || deskId || 'DEFAULT', db);
                if (!leaseAuth.allowed) {
                    socket.write(`HTTP/1.1 ${leaseAuth.status || 401} Unauthorized\r\n\r\n`);
                    socket.destroy();
                    return;
                }
            }

            const accept = crypto.createHash('sha1').update(String(key).trim() + WS_GUID).digest('base64');
            socket.write(
                'HTTP/1.1 101 Switching Protocols\r\n' +
                'Upgrade: websocket\r\n' +
                'Connection: Upgrade\r\n' +
                `Sec-WebSocket-Accept: ${accept}\r\n\r\n`
            );
            socket.setNoDelay(true);

            const client = { socket, role, deskId, targetId, normDesk, normTarget };
            if (role === 'host' && normDesk) {
                this._addClient(this.hosts, normDesk, client);
            } else if (normTarget) {
                this._addClient(this.viewers, normTarget, client);
            }

            this.sendText(socket, { type: 'ws_ready', role, deskId, targetId, ts: Date.now() });

            let rxBuf = Buffer.alloc(0);
            socket.on('data', (chunk) => {
                if (rxBuf.length + chunk.length > MAX_WS_RX_BYTES) {
                    try { socket.destroy(); } catch (_) {}
                    return;
                }
                rxBuf = Buffer.concat([rxBuf, chunk]);
                while (rxBuf.length >= 2) {
                    const frame = tryDecodeWsFrame(rxBuf);
                    if (!frame) break;
                    rxBuf = rxBuf.subarray(frame.totalLen);

                    if (frame.opcode === 0x8) { // Close
                        try { socket.write(encodeWsFrame(0x8, Buffer.alloc(0))); } catch (_) {}
                        socket.end();
                        return;
                    }
                    if (frame.opcode === 0x9) { // Ping -> Pong
                        try { socket.write(encodeWsFrame(0xA, frame.payload)); } catch (_) {}
                        continue;
                    }
                    if (frame.opcode === 0x2) { // Binary JPEG frame from Host
                        const tId = client.deskId || client.targetId;
                        const tNorm = normalizeKey(tId);
                        if (tId && frame.payload.length > 0) {
                            const entry = { rawBytes: frame.payload, timestamp: Date.now() };
                            this.relayFrames.set(tId, entry);
                            if (tNorm) this.relayFrames.set(tNorm, entry);
                            const watchers = this.viewers.get(tNorm);
                            if (watchers) {
                                for (const w of watchers) {
                                    if (!w.socket || w.socket.destroyed || w.socket.writableLength > MAX_WS_WRITE_BACKLOG) continue;
                                    this.sendBinary(w.socket, frame.payload);
                                }
                            }
                        }
                        continue;
                    }
                    if (frame.opcode === 0x1) { // Text JSON message (input or ping)
                        try {
                            const msg = JSON.parse(frame.payload.toString('utf8'));
                            if (!msg) continue;
                            if (msg.type === 'ping') {
                                this.sendText(socket, { type: 'pong', ts: Date.now() });
                            } else if (msg.type === 'input' || msg.event || msg.action) {
                                const tgt = String(msg.targetId || client.targetId || '').trim();
                                const tgtNorm = normalizeKey(tgt);
                                const ev = msg.event || msg;
                                const hostSet = this.hosts.get(tgtNorm);
                                let delivered = false;
                                if (hostSet && hostSet.size > 0) {
                                    for (const h of hostSet) {
                                        if (this.sendText(h.socket, { type: 'input', event: ev })) delivered = true;
                                    }
                                }
                                if (!delivered && tgt) {
                                    // Fallback queue for HTTP pull_input hosts
                                    const qKey = tgtNorm || tgt;
                                    let qArr = this.relayInputs.get(qKey);
                                    if (!qArr) { qArr = []; this.relayInputs.set(qKey, qArr); }
                                    qArr.push(ev);
                                    if (qArr.length > 120) qArr.splice(0, qArr.length - 120);
                                }
                            }
                        } catch (_) {}
                    }
                }
            });

            const cleanup = () => {
                if (role === 'host' && normDesk) this._removeClient(this.hosts, normDesk, client);
                if (normTarget) this._removeClient(this.viewers, normTarget, client);
            };
            socket.on('close', cleanup);
            socket.on('error', cleanup);
        });
    }
}

module.exports = { WsRelayHub };
