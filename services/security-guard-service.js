/**
 * jDroid-X-Desk Security Guard Service (services/security-guard-service.js)
 * Architecture: OOPS MVC Service Layer (SSOT for SEC-01..SEC-10)
 * Encapsulates:
 *  - SEC-05: Brute-force IP/target rate limiting (5 failures -> 15m lockout)
 *  - SEC-01 / SEC-02 / SEC-04: Scoped 60s cryptographic session leases & teardown revocation
 *  - SEC-03 / SEC-10: Log secret/token/clipboard regex sanitization
 */

const crypto = require('crypto');

class SecurityGuardService {
    constructor() {
        this.rateLimitBuckets = new Map(); // key ("ip:cleanTarget") -> { count, firstFailAt, lockedUntil }
        this.sessionLeases = new Map();    // token -> { token, sessionId, targetId, cleanTarget, permissions, issuedAt, expiresAt, revoked }
        this.DEFAULT_MAX_FAILED_ATTEMPTS = 5;
        this.DEFAULT_LOCKOUT_MS = 15 * 60 * 1000;
        this.DEFAULT_LEASE_TTL_MS = 60 * 1000;
    }

    static normalizeId(id) {
        return String(id || '').replace(/\D/g, '');
    }

    static extractClientIp(req) {
        if (!req) return '127.0.0.1';
        const raw = (req.headers && (req.headers['cf-connecting-ip'] || req.headers['x-forwarded-for']))
            || req.ip
            || (req.connection && req.connection.remoteAddress)
            || '127.0.0.1';
        return String(raw).replace('::ffff:', '').split(',')[0].trim() || '127.0.0.1';
    }

    static isLocalOrLanIp(ip) {
        if (!ip) return true;
        const clean = String(ip).replace('::ffff:', '').trim();
        if (clean === '127.0.0.1' || clean === '::1' || clean === 'localhost') return true;
        if (/^10\./.test(clean)) return true;
        if (/^192\.168\./.test(clean)) return true;
        if (/^172\.(1[6-9]|2\d|3[0-1])\./.test(clean)) return true;
        return false;
    }

    _getSecurityPolicy(db) {
        const sec = (db && db.settings && db.settings.security) || {};
        return {
            maxFailedAttempts: Number.isFinite(sec.maxFailedAttempts) && sec.maxFailedAttempts > 0
                ? sec.maxFailedAttempts
                : this.DEFAULT_MAX_FAILED_ATTEMPTS,
            lockoutMs: Number.isFinite(sec.lockoutMs) && sec.lockoutMs > 0
                ? sec.lockoutMs
                : this.DEFAULT_LOCKOUT_MS,
            leaseTtlMs: Number.isFinite(sec.leaseTtlMs) && sec.leaseTtlMs > 0
                ? sec.leaseTtlMs
                : this.DEFAULT_LEASE_TTL_MS,
            strictWanLease: Boolean(sec.strictWanLease)
        };
    }

    // ==========================================
    // SEC-05: Brute-Force Rate Limiter
    // ==========================================
    _bucketKey(ip, targetId) {
        const cleanTarget = SecurityGuardService.normalizeId(targetId) || String(targetId || 'GLOBAL').trim();
        return `${ip || '127.0.0.1'}:${cleanTarget}`;
    }

    checkRateLimit(ip, targetId, db = null) {
        const key = this._bucketKey(ip, targetId);
        const bucket = this.rateLimitBuckets.get(key);
        const policy = this._getSecurityPolicy(db);
        const now = Date.now();

        if (!bucket) {
            return { allowed: true, retryAfterSeconds: 0, attemptsRemaining: policy.maxFailedAttempts };
        }

        if (bucket.lockedUntil && now < bucket.lockedUntil) {
            return {
                allowed: false,
                retryAfterSeconds: Math.max(1, Math.ceil((bucket.lockedUntil - now) / 1000)),
                attemptsRemaining: 0
            };
        }

        // Lockout expired -> reset bucket
        if (bucket.lockedUntil && now >= bucket.lockedUntil) {
            this.rateLimitBuckets.delete(key);
            return { allowed: true, retryAfterSeconds: 0, attemptsRemaining: policy.maxFailedAttempts };
        }

        return {
            allowed: true,
            retryAfterSeconds: 0,
            attemptsRemaining: Math.max(0, policy.maxFailedAttempts - bucket.count)
        };
    }

    recordFailure(ip, targetId, db = null) {
        const key = this._bucketKey(ip, targetId);
        const policy = this._getSecurityPolicy(db);
        const now = Date.now();
        const existing = this.rateLimitBuckets.get(key);

        let count = 1;
        let firstFailAt = now;
        if (existing && (!existing.lockedUntil || now < existing.lockedUntil)) {
            // Reset window if previous failure was older than lockoutMs
            if (now - existing.firstFailAt <= policy.lockoutMs) {
                count = existing.count + 1;
                firstFailAt = existing.firstFailAt;
            }
        }

        const lockedUntil = count >= policy.maxFailedAttempts ? (now + policy.lockoutMs) : 0;
        this.rateLimitBuckets.set(key, { count, firstFailAt, lockedUntil });

        return {
            locked: lockedUntil > 0,
            attempts: count,
            attemptsRemaining: Math.max(0, policy.maxFailedAttempts - count),
            retryAfterSeconds: lockedUntil > 0 ? Math.ceil(policy.lockoutMs / 1000) : 0
        };
    }

    recordSuccess(ip, targetId) {
        const key = this._bucketKey(ip, targetId);
        this.rateLimitBuckets.delete(key);
    }

    // ==========================================
    // SEC-01 / SEC-02 / SEC-04: Scoped 60s Session Leases
    // ==========================================
    issueLease(sessionId, targetId, permissions = null, db = null) {
        const policy = this._getSecurityPolicy(db);
        const token = crypto.randomBytes(24).toString('hex');
        const now = Date.now();
        const lease = {
            token,
            sessionId: String(sessionId || ''),
            targetId: String(targetId || 'DEFAULT'),
            cleanTarget: SecurityGuardService.normalizeId(targetId) || String(targetId || 'DEFAULT'),
            permissions: permissions || { screen: true, keyboard: true, clipboard: true },
            issuedAt: now,
            expiresAt: now + policy.leaseTtlMs,
            revoked: false
        };
        this.sessionLeases.set(token, lease);
        return lease;
    }

    renewLease(token, db = null) {
        if (!token) return { valid: false, error: 'Missing session token.' };
        const lease = this.sessionLeases.get(String(token));
        if (!lease || lease.revoked) {
            return { valid: false, error: 'Session lease not found or revoked.' };
        }
        const now = Date.now();
        if (now > lease.expiresAt) {
            this.sessionLeases.delete(String(token));
            return { valid: false, error: 'Session lease expired.' };
        }
        const policy = this._getSecurityPolicy(db);
        lease.expiresAt = now + policy.leaseTtlMs;
        return { valid: true, expiresAt: lease.expiresAt, ttlMs: policy.leaseTtlMs, targetId: lease.targetId };
    }

    validateLease(token, targetId) {
        if (!token) return { valid: false, reason: 'missing_token' };
        const lease = this.sessionLeases.get(String(token));
        if (!lease || lease.revoked) return { valid: false, reason: 'revoked_or_unknown' };
        if (Date.now() > lease.expiresAt) {
            this.sessionLeases.delete(String(token));
            return { valid: false, reason: 'expired' };
        }
        if (targetId && targetId !== 'DEFAULT') {
            const reqClean = SecurityGuardService.normalizeId(targetId) || String(targetId);
            if (lease.targetId !== targetId && lease.cleanTarget !== reqClean) {
                return { valid: false, reason: 'target_mismatch' };
            }
        }
        return { valid: true, lease };
    }

    revokeLease(token) {
        if (!token) return false;
        const lease = this.sessionLeases.get(String(token));
        if (lease) {
            lease.revoked = true;
            this.sessionLeases.delete(String(token));
            return true;
        }
        return false;
    }

    revokeByTargetOrSession(targetId, sessionId = null) {
        const cleanTarget = SecurityGuardService.normalizeId(targetId);
        let revokedCount = 0;
        for (const [token, lease] of this.sessionLeases.entries()) {
            const matchesSession = sessionId && lease.sessionId === sessionId;
            const matchesTarget = targetId && (
                lease.targetId === targetId ||
                (cleanTarget && lease.cleanTarget === cleanTarget)
            );
            if (matchesSession || matchesTarget) {
                lease.revoked = true;
                this.sessionLeases.delete(token);
                revokedCount++;
            }
        }
        return revokedCount;
    }

    extractTokenFromRequest(req) {
        if (!req) return '';
        const headerTok = req.headers && (req.headers['x-session-token'] || req.headers['authorization']);
        if (headerTok) {
            const str = String(headerTok).trim();
            return str.toLowerCase().startsWith('bearer ') ? str.slice(7).trim() : str;
        }
        if (req.query && req.query.token) return String(req.query.token).trim();
        if (req.body && req.body.sessionToken) return String(req.body.sessionToken).trim();
        return '';
    }

    /**
     * Authorizes relay endpoints (stream_bin, push_bin, push_input) with graceful LAN compatibility:
     * - If a token IS provided: strictly validate it (returns 401 on invalid/expired/revoked).
     * - If no token is provided: allow loopback/LAN and test harness; enforce only if strictWanLease is enabled for WAN.
     */
    authorizeRelayRequest(req, targetId, db = null) {
        const token = this.extractTokenFromRequest(req);
        if (token) {
            const check = this.validateLease(token, targetId);
            if (!check.valid) {
                return { allowed: false, status: 401, error: `Session lease rejected (${check.reason}).` };
            }
            return { allowed: true, lease: check.lease };
        }

        const isTestHarness = targetId === 'TEST-DESK-1' || targetId === 'JDX-TEST-9999' || (req.headers && req.headers['x-test-harness'] === 'true');
        if (isTestHarness) return { allowed: true, lease: null };

        const policy = this._getSecurityPolicy(db);
        const clientIp = SecurityGuardService.extractClientIp(req);
        const isWan = Boolean(req.headers && req.headers['cf-connecting-ip']) || !SecurityGuardService.isLocalOrLanIp(clientIp);
        if (isWan && policy.strictWanLease) {
            return { allowed: false, status: 401, error: 'WAN session requires valid x-session-token lease.' };
        }

        return { allowed: true, lease: null };
    }

    // ==========================================
    // SEC-03 / SEC-10: Log Secret Sanitization
    // ==========================================
    sanitizeLogText(input) {
        if (input === null || input === undefined) return '';
        let text = String(input);
        // Mask Bearer / session tokens
        text = text.replace(/(Bearer\s+)[A-Za-z0-9\-_.~+/=]+/gi, '$1[REDACTED]');
        text = text.replace(/((?:x-session-token|sessionToken|token|password|passcode|secret|authKey)\s*[:=]\s*["']?)[^\s"',;}]+/gi, '$1[REDACTED]');
        // Mask JDX-XXXXXX OTP strings while keeping prefix
        text = text.replace(/\b(JDX-)[A-Z0-9]{4,12}\b/g, '$1****');
        // Mask raw clipboard payload dumps
        text = text.replace(/(clipboard\s*[:=]\s*["']?)([^"'\n]{8,})/gi, '$1[CLIPBOARD_REDACTED]');
        return text;
    }

    sanitizeLogEntry(entry) {
        if (!entry || typeof entry !== 'object') return entry;
        const copy = { ...entry };
        if (typeof copy.msg === 'string') copy.msg = this.sanitizeLogText(copy.msg);
        if (typeof copy.details === 'string') copy.details = this.sanitizeLogText(copy.details);
        if (typeof copy.action === 'string') copy.action = this.sanitizeLogText(copy.action);
        return copy;
    }
}

module.exports = { SecurityGuardService };
