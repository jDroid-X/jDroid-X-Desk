const assert = require('assert');
const crypto = require('crypto');
const {
    EdgeBridgeClient,
    resolveEdgeBaseUrl,
    DEFAULT_DEV_EDGE_URL,
    DEFAULT_PRD_EDGE_URL,
    DEFAULT_USER_AGENT
} = require('./edge-bridge-client');

async function run() {
    // 1. Environment URL resolution
    assert.strictEqual(resolveEdgeBaseUrl({ appEnv: 'development' }), DEFAULT_DEV_EDGE_URL);
    assert.strictEqual(resolveEdgeBaseUrl({ appEnv: 'production' }), DEFAULT_PRD_EDGE_URL);
    assert.strictEqual(resolveEdgeBaseUrl({ appEnv: 'prd', customUrl: 'https://custom.example.com/' }), 'https://custom.example.com');

    // 2. Bearer + HMAC-SHA256 signing (ms epoch) + non-default User-Agent
    const client = new EdgeBridgeClient({
        appEnv: 'development',
        bearerToken: 'tok_test',
        hmacSecret: 'hmac_test'
    });
    const body = JSON.stringify({ deskId: '123456789' });
    const ts = 1798370000000;
    const headers = client.buildSignedHeaders(body, ts);
    assert.strictEqual(headers['Authorization'], 'Bearer tok_test');
    assert.strictEqual(headers['User-Agent'], DEFAULT_USER_AGENT);
    assert.strictEqual(headers['X-Bridge-Timestamp'], String(ts));
    const expectedSig = crypto.createHmac('sha256', 'hmac_test').update(`${ts}.${body}`).digest('hex');
    assert.strictEqual(headers['X-Bridge-Signature'], expectedSig);

    // 3. WebSocket URL builder
    assert.strictEqual(
        client.getWsUrl('123456789'),
        'wss://desk-dev.jdroid-x.com/api/bridge/ws?deskId=123456789'
    );

    // 4. Server time skew sync via mocked fetch
    const futureIso = new Date(Date.now() + 60000).toISOString();
    const mockClient = new EdgeBridgeClient({
        appEnv: 'development',
        fetchImpl: async () => ({
            ok: true,
            status: 200,
            headers: { get: (k) => (k === 'X-Server-Time' ? futureIso : null) },
            text: async () => JSON.stringify({ success: true, mode: 'ACTIVE' })
        })
    });
    const res = await mockClient.getStatus();
    assert.strictEqual(res.ok, true);
    assert.strictEqual(res.status, 200);
    assert.ok(res.serverTimeOffsetMs > 45000 && res.serverTimeOffsetMs < 75000);

    // 5. Explicit wake() and sleep() signed lifecycle methods
    const wakeRes = await mockClient.wake({ deskId: 'desk-web-portal' });
    assert.strictEqual(wakeRes.ok, true);
    const sleepRes = await mockClient.sleep({ deskId: 'kaggle-worker', force: true });
    assert.strictEqual(sleepRes.ok, true);
    console.log('EDGE_BRIDGE_CLIENT_TESTS_PASS (5/5)');
}

run().catch((err) => {
    console.error(err);
    process.exit(1);
});
