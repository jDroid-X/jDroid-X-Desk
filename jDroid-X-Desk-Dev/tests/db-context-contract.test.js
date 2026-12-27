/**
 * E-11 Export-Contract Test for models/db-context.js
 * Verifies every required SSOT export, merged security keys (GAP-09),
 * APP_ENV detection (GAP-03), lease defaults (GAP-29), and validateSettings (E-10).
 * Run: node tests/db-context-contract.test.js
 */
const assert = require('assert');
const dbContext = require('../models/db-context');

const REQUIRED_EXPORTS = [
    'ROOT_DIR',
    'DB_PATH',
    'DEFAULT_SETTINGS',
    'DEFAULT_SCHEMA',
    'APP_ENV',
    'IS_DEV_WORKSPACE',
    'LEASE_DEFAULTS',
    'readDB',
    'writeDB',
    'getDatabase',
    'saveDB',
    'validateSettings',
    'getAppVersion',
    'purgeOldLogs',
    'deepMerge',
    'deleteWorkstationCascade'
];

for (const name of REQUIRED_EXPORTS) {
    assert.ok(name in dbContext, `Missing required dbContext export: ${name}`);
}

// GAP-09: Verify merged security object retained ALL keys
const sec = dbContext.DEFAULT_SETTINGS.security;
for (const key of ['otpPrefix', 'otpLength', 'curtainEnabledOnUnattended', 'maxFailedAttempts', 'lockoutMs', 'leaseTtlMs', 'leaseRenewIntervalMs', 'staleReconcileMs', 'strictWanLease']) {
    assert.ok(key in sec, `Missing merged security key: ${key}`);
}

// GAP-29: Verify lease SSOT invariants
assert.strictEqual(sec.leaseRenewIntervalMs, 30000);
assert.strictEqual(sec.leaseTtlMs, 90000);
assert.ok(sec.leaseRenewIntervalMs < sec.leaseTtlMs, 'leaseRenewIntervalMs must be < leaseTtlMs');

// E-05: schemaVersion: 2
assert.strictEqual(dbContext.DEFAULT_SETTINGS.schemaVersion, 2);

// E-10: validateSettings rejects bad lease interval
assert.strictEqual(dbContext.validateSettings(dbContext.DEFAULT_SETTINGS).valid, true);
assert.strictEqual(
    dbContext.validateSettings({ security: { leaseRenewIntervalMs: 90000, leaseTtlMs: 30000 } }).valid,
    false
);

// Backward-compatible aliases (no-deletion Strangler contract)
assert.strictEqual(dbContext.getDatabase, dbContext.readDB);
assert.strictEqual(dbContext.saveDB, dbContext.writeDB);

console.log('[PASS] db-context export-contract test (E-11, GAP-03/09/29, E-05/10)');
