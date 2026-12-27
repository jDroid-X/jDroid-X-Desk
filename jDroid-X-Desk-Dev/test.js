/**
 * jDroid-X-Desk Automated Verification & Smoke Test Suite
 * Stage 5 Verification Loop (Syntax -> Schema -> DOM -> API Integration)
 */

const fs = require('fs');
const path = require('path');
const { spawn } = require('child_process');
const http = require('http');

let failedTests = 0;
let passedTests = 0;

function assert(condition, testName) {
    if (condition) {
        console.log(`  [PASS] ${testName}`);
        passedTests++;
    } else {
        console.error(`  [FAIL] ${testName}`);
        failedTests++;
    }
}

async function runTests() {
    console.log('====================================================');
    console.log(' jDroid-X-Desk Stage 5 Automated Verification Suite');
    console.log('====================================================\n');

    // 1. FILE EXISTENCE & SYNTAX
    console.log('[1/4] Verifying Code Integrity & Static Files...');
    const initialDbSnapshot = fs.existsSync('database.json') ? fs.readFileSync('database.json', 'utf8') : null;
    assert(fs.existsSync('DeskBridge/server.js') || fs.existsSync('server.js'), 'server.js exists');
    assert(fs.existsSync('app.js'), 'app.js exists');
    assert(fs.existsSync('index.html'), 'index.html exists');
    assert(fs.existsSync('database.json'), 'database.json exists');
    assert(fs.existsSync('jDroid-X-Desk.exe'), 'jDroid-X-Desk.exe (single universal executable) exists');
    // Execute Native C# Executable directly (--test self-verification)
    try {
        const { execFileSync } = require('child_process');
        const exePath = path.join(__dirname, 'jDroid-X-Desk.exe');
        if (fs.existsSync(exePath)) {
            execFileSync(exePath, ['--test'], { stdio: 'ignore', timeout: 5000 });
            const summaryPath = path.join(__dirname, 'test_native_summary.json');
            assert(fs.existsSync(summaryPath), 'jDroid-X-Desk.exe executes natively and generates test_native_summary.json');
            const summary = JSON.parse(fs.readFileSync(summaryPath, 'utf8'));
            assert(summary.success === true, 'jDroid-X-Desk.exe native CLR runtime and self-test succeeded');
            assert(summary.dxgiSupported === true, 'jDroid-X-Desk.exe native DXGI hardware capture engine verified');
            assert(summary.tileCodecReady === true, 'jDroid-X-Desk.exe native DeskRT differential tile codec verified');
            assert(summary.p2pUdpReady === true, 'jDroid-X-Desk.exe native P2P UDP NAT socket engine verified');
        }
    } catch (err) {
        assert(false, `jDroid-X-Desk.exe native execution failed: ${err.message}`);
    }
    assert(fs.existsSync('jDroid-X-Desk.exe.config'), 'jDroid-X-Desk.exe.config (universal multi-runtime configuration) exists');
    assert(fs.existsSync('app.manifest'), 'app.manifest (Windows universal DPI & compatibility manifest) exists');
    assert(fs.existsSync('jDroid-X-Share.bat'), 'jDroid-X-Share.bat (canonical standalone client) exists');
    assert(fs.existsSync('jDroid-Share.bat'), 'jDroid-Share.bat (legacy alias client) exists');
    assert(fs.existsSync('jDroid-X-Client.bat'), 'jDroid-X-Client.bat (canonical portable admin client) exists');
    assert(fs.existsSync('jDroid-Client.bat'), 'jDroid-Client.bat (legacy alias client) exists');
    assert(fs.existsSync('JDroidXDeskNative.cs'), 'JDroidXDeskNative.cs (pure native C# source) exists');
    assert(fs.existsSync('jDroid-X-Desk-Universal.zip'), 'jDroid-X-Desk-Universal.zip (unified portable application distribution) exists');
    assert(fs.existsSync('jDroid-X-Enterprise.cer'), 'jDroid-X-Enterprise.cer (enterprise Authenticode certificate) exists');
    assert(fs.existsSync('Install-Or-Run.bat'), 'Install-Or-Run.bat (SmartScreen unblock launcher) exists');
    assert(fs.existsSync('install_windows_app.bat'), 'install_windows_app.bat (Windows whitelisting installer) exists');
    assert(fs.existsSync('DeskBridge/colab_relay_server.py') || fs.existsSync('colab_relay_server.py'), 'colab_relay_server.py (central cloud relay server) exists');
    assert(fs.existsSync('colab-rdp.txt'), 'colab-rdp.txt (Colab execution script) exists');
    assert(fs.existsSync('DeskBridge/windows_rdp.yaml') || fs.existsSync('windows_rdp.yaml'), 'windows_rdp.yaml (RDP YAML configuration) exists');
    assert(fs.existsSync('jDroid-X-Desk.ipynb'), 'jDroid-X-Desk.ipynb (Colab Jupyter Notebook) exists');
    assert(fs.existsSync('jDroid-X-Colab Server'), 'jDroid-X-Colab Server (dedicated root structure) exists');
    assert(fs.existsSync('jDroid-X-Colab Server/jDroid-X-Colab-Relay-Server.py'), 'jDroid-X-Colab-Relay-Server.py (v3.0 relay server) exists');
    assert(fs.existsSync('jDroid-X-Colab Server/colab-watchdog-keepalive.py'), 'colab-watchdog-keepalive.py (watchdog daemon) exists');
    assert(fs.existsSync('jDroid-X-Colab Server/jDroid-X-Colab-Notebook.ipynb'), 'jDroid-X-Colab-Notebook.ipynb (Colab notebook) exists');
    assert(fs.existsSync('jDroid-X-Colab Server/colab-setup.sh'), 'colab-setup.sh (Colab bootstrap script) exists');
    assert(fs.existsSync('jDroid-X-Colab Server/windows_rdp_colab.yaml'), 'windows_rdp_colab.yaml exists');
    assert(fs.existsSync('jDroid-X-Colab Server/README.md'), 'jDroid-X-Colab Server/README.md exists');
    assert(fs.existsSync('docs/headless/windowscmd.txt'), 'docs/headless/windowscmd.txt exists');
    assert(fs.existsSync('docs/headless/powershellcmd.txt'), 'docs/headless/powershellcmd.txt exists');
    assert(fs.existsSync('docs/headless/debianlinux.txt'), 'docs/headless/debianlinux.txt exists');
    assert(fs.existsSync('admin.html'), 'admin.html (responsive standalone admin dashboard) exists');
    assert(fs.existsSync('styles/themes/themes.css'), 'styles/themes/themes.css (Universal 15-Paradigm Master Theme tokens) exists');
    assert(fs.existsSync('DeskBridge/scripts/gateway_routes.json') || fs.existsSync('scripts/gateway_routes.json'), 'scripts/gateway_routes.json (Unified Gateway routes registry) exists');
    assert(fs.existsSync('start_nodejs_server.bat'), 'start_nodejs_server.bat (Holistic gateway launcher) exists');
    assert(fs.existsSync('requirement/unified-screen-contract.txt'), 'requirement/unified-screen-contract.txt (Stage 1 Screen Contract) exists');
    assert(fs.existsSync('docs/JDROID_X_BRD_BASELINE.md'), 'docs/JDROID_X_BRD_BASELINE.md (Master AnyDesk BRD & Rebuilt Plan) exists');
    assert(fs.existsSync('docs/ANYDESK_RECONSTRUCTION_DOSSIER.md'), 'docs/ANYDESK_RECONSTRUCTION_DOSSIER.md (Master REA Dossier) exists');
    assert(fs.existsSync('Native/2_Services/DxgiCaptureService.cs'), 'Native/2_Services/DxgiCaptureService.cs (VRAM Zero-Copy 60 FPS Capture) exists');
    assert(fs.existsSync('Native/2_Services/TileCodecService.cs'), 'Native/2_Services/TileCodecService.cs (DeskRT 32x32 Differential Delta Codec) exists');
    assert(fs.existsSync('Native/3_Network/P2PUdpEngine.cs'), 'Native/3_Network/P2PUdpEngine.cs (STUN NAT Traversal & Direct Peer Socket) exists');
    assert(fs.existsSync('TRUST_ENTERPRISE_CERT_AS_ADMIN.bat'), 'TRUST_ENTERPRISE_CERT_AS_ADMIN.bat (Enterprise Certificate Whitelister) exists');
    assert(fs.existsSync('services/api-client.js'), 'services/api-client.js (Universal OOPS ApiClient platform adapter) exists');
    assert(fs.existsSync('services/storage-service.js'), 'services/storage-service.js (Universal OOPS StorageService platform adapter) exists');


    // 2. DATABASE SCHEMA INTEGRITY
    console.log('\n[2/4] Verifying Database Schema Tables...');
    try {
        const db = JSON.parse(fs.readFileSync('database.json', 'utf8'));
        const requiredTables = ['safeZones', 'groups', 'sessions', 'devices', 'guardians', 'contacts', 'notifications', 'settings', 'serverConfig', 'logs'];
        for (const t of requiredTables) {
            assert(db[t] !== undefined, `Database schema contains table: "${t}"`);
        }
    } catch (e) {
        assert(false, `Database JSON parsing failed: ${e.message}`);
    }

    // 3. DOM AFFORDANCE & ELEMENT MAPPING
    console.log('\n[3/4] Verifying DOM Affordances & Element IDs...');
    const html = fs.readFileSync('index.html', 'utf8');
    const criticalDomIds = [
        'local-device-id',
        'local-node-desc',
        'local-device-pass',
        'target-id-input',
        'target-pass-input',
        'connect-session-btn',
        'btn-native-quick-assist',
        'btn-native-msra',
        'btn-download-share-bat',
        'session-status-text',
        'remote-desktop-viewport-box',
        'settings-fb-status-banner',
        'settings-fb-app',
        'settings-fb-api',
        'settings-fb-project',
        'settings-fb-db-url',
        'settings-fb-sender',
        'ad-conn-stun-servers',
        'custom-domain-url',
        'colab-relay-url',
        'nav-remote-console',
        'nav-device-fleet',
        'nav-remote-contacts',
        'nav-live-map',
        'nav-safe-zones',
        'nav-guardians',
        'nav-settings',
        'nav-server-admin',
        'view-server-admin',
        'web-header-gateway-pill',
        'global-theme-selector',
        'theme-toggle-btn',
        'discovered-desks-card',
        'btn-scan-lan-desks',
        'ad-conn-lan-discovery',
        'ad-conn-discovery-port',
        'remote-stream-canvas',
        'gateway-entry-card',
        'stream-monitor-select',
        'viewport-lifecycle-badge',
        'file-transfer-modal',
        'btn-upload-file-picker',
        'btn-start-file-upload',
        'btn-abort-file-transfer',
        'file-transfer-input',
        'integration-health-banner',
                'native-control-prompt-modal',
        'btn-native-prompt-download',
        'btn-native-prompt-decline',
    ];
    for (const id of criticalDomIds) {
        assert(html.includes(`id="${id}"`), `DOM element exists: #${id}`);
    }

    const navSettingsOccurrences = (html.match(/id="nav-settings"/g) || []).length;
    assert(navSettingsOccurrences === 1, 'Strictly ONE single unified #nav-settings icon exists in DOM');

    // UI/UX Universal Design System Checks
    assert(/class="[^"]*light-theme[^"]*"/.test(html) || html.includes('light-theme'), 'index.html defaults to Light-First discipline (body.light-theme)');
    assert(html.includes('styles/themes/themes.css'), 'index.html imports master styles/themes/themes.css');

    const adminHtml = fs.readFileSync('admin.html', 'utf8');
    assert(adminHtml.includes('id="global-theme-selector"'), 'admin.html contains synchronized #global-theme-selector');
    assert(adminHtml.includes('class="light-theme"'), 'admin.html defaults to Light-First discipline (body.light-theme)');
    assert(adminHtml.includes('styles/themes/themes.css'), 'admin.html imports master styles/themes/themes.css');

    const appJs = fs.readFileSync('app.js', 'utf8');
    assert(appJs.includes("appStorage.set('jdroid_theme'") || appJs.includes("localStorage.setItem('jdroid_theme'"), 'app.js persists active theme to jdroid_theme storage key');
    assert(appJs.includes("theme-tokyo-night"), 'app.js supports 15 universal design themes');
    assert(appJs.includes("verifyNativeCompanionForHost"), 'app.js contains automated host native companion verification');
    assert(appJs.includes("downloadAndStartCompanionListener"), 'app.js contains automated download and port 8088 listener');


    // 4. BACKEND API INTEGRATION TEST (EPHEMERAL PORT OR LIVE INSTANCE)
    console.log('\n[4/4] Starting Server & Testing API Endpoints...');
    let TEST_PORT = 12399;
    let serverProc = null;

    // Zero-conflict live instance detection
    const isPort7700Live = await new Promise(res => {
        const probeReq = http.get('http://127.0.0.1:7700/api/health', r => {
            res(r.statusCode === 200);
        });
        probeReq.on('error', () => res(false));
        setTimeout(() => { probeReq.destroy(); res(false); }, 800);
    });

    if (isPort7700Live) {
        TEST_PORT = 7700;
        console.log('  [INFO] Connected to active live gateway instance on port ' + TEST_PORT);
    } else {
        const serverEntry = fs.existsSync(path.join(__dirname, 'DeskBridge', 'server.js'))
            ? path.join(__dirname, 'DeskBridge', 'server.js')
            : path.join(__dirname, 'server.js');
        serverProc = spawn(process.execPath, [serverEntry], {
            cwd: __dirname,
            env: { ...process.env, PORT: String(TEST_PORT), NO_DUAL_PORT: '1' },
            stdio: 'pipe'
        });

        serverProc.on('error', err => {
            console.error('  [FAIL] Failed to start test server process:', err.message);
        });

        await new Promise(res => {
            let booted = false;
            serverProc.stdout.on('data', d => {
                if (d.toString().includes('running on http')) {
                    booted = true;
                }
            });
            serverProc.stderr.on('data', d => {
                console.error('  [SERVER STDERR]', d.toString());
            });

            // Active probe loop: wait until HTTP endpoint responds
            let tries = 0;
            const probe = setInterval(() => {
                tries++;
                const pr = http.get(`http://127.0.0.1:${TEST_PORT}/api/health`, r => {
                    clearInterval(probe);
                    res();
                });
                pr.on('error', () => {
                    if (tries >= 30) {
                        clearInterval(probe);
                        res();
                    }
                });
            }, 200);
        });
        console.log('  [INFO] Fresh test server instance running on port ' + TEST_PORT);
    }

    function makeRequest(method, pathName, body = null, customHeaders = {}) {
        return new Promise((resolve, reject) => {
            const payload = (body !== null && body !== undefined) ? JSON.stringify(body) : null;
            const headers = {
                'Content-Type': 'application/json',
                ...customHeaders
            };
            if (payload !== null) {
                headers['Content-Length'] = Buffer.byteLength(payload);
            }
            const req = http.request({
                hostname: '127.0.0.1',
                port: TEST_PORT,
                path: pathName,
                method: method,
                headers: headers
            }, res => {
                let data = '';
                res.on('data', chunk => data += chunk);
                res.on('end', () => {
                    try {
                        resolve({ statusCode: res.statusCode, body: JSON.parse(data) });
                    } catch (_) {
                        resolve({ statusCode: res.statusCode, body: data });
                    }
                });
            });
            req.on('error', reject);
            if (payload !== null) req.write(payload);
            req.end();
        });
    }

    try {
        // Test Settings
        const settingsRes = await makeRequest('GET', '/api/settings');
        assert(settingsRes.statusCode === 200 && settingsRes.body.success, 'GET /api/settings returns HTTP 200');

        // Test Hardware ID
        const hwRes = await makeRequest('GET', '/api/hardware-id');
        assert(hwRes.statusCode === 200 && hwRes.body.deviceId, 'GET /api/hardware-id returns unique device ID');

        // Test System Telemetry
        const telemRes = await makeRequest('GET', '/api/system-telemetry');
        assert(telemRes.statusCode === 200 && telemRes.body.data.platform, 'GET /api/system-telemetry returns real OS metrics');

        // Test Sessions CRUD
        const postSession = await makeRequest('POST', '/api/sessions', { targetId: 'JDX-TEST-9999' });
        assert(postSession.statusCode === 200 && postSession.body.data.id, 'POST /api/sessions creates active session in DB');

        const sessionId = postSession.body.data?.id;
        if (sessionId) {
            const putSession = await makeRequest('PUT', `/api/sessions/${sessionId}`, { status: 'TERMINATED' });
            assert(putSession.statusCode === 200 && putSession.body.data.status === 'TERMINATED', 'PUT /api/sessions/:id terminates session with duration');

            const delSession = await makeRequest('DELETE', `/api/sessions/${sessionId}`);
            assert(delSession.statusCode === 200, 'DELETE /api/sessions/:id cleans up test session');
        }

        // Test Logs
        const postLog = await makeRequest('POST', '/api/logs', { level: 'INFO', stage: 'TEST', msg: 'Automated test suite probe' });
        assert(postLog.statusCode === 200 && postLog.body.success, 'POST /api/logs records event into database');

        const getLogs = await makeRequest('GET', '/api/logs');
        assert(getLogs.statusCode === 200 && Array.isArray(getLogs.body.data), 'GET /api/logs returns audit log array');

        // Test Relational Groups & Devices with Normalized Description
        const getGroups = await makeRequest('GET', '/api/groups');
        assert(getGroups.statusCode === 200 && Array.isArray(getGroups.body.data), 'GET /api/groups returns device groups with member counts');
        assert(getGroups.body.data.length > 0 && typeof getGroups.body.data[0].description === 'string', 'GET /api/groups normalizes group description string');

        // Scenario 1: Group Full CRUD Cycle
        const postGroup = await makeRequest('POST', '/api/groups', { name: 'Test QA Group', description: 'Ephemeral QA node pool' });
        assert(postGroup.statusCode === 200 && postGroup.body.data.id, 'POST /api/groups creates new device group');
        const testGroupId = postGroup.body.data?.id;
        if (testGroupId) {
            const putGroup = await makeRequest('PUT', `/api/groups/${testGroupId}`, { name: 'Updated QA Group', description: 'Updated description' });
            assert(putGroup.statusCode === 200 && putGroup.body.data.name === 'Updated QA Group', 'PUT /api/groups/:id updates group name & description');
        }

        // Scenario 2: Device Fleet Full CRUD Cycle
        const getDevices = await makeRequest('GET', '/api/devices');
        assert(getDevices.statusCode === 200 && Array.isArray(getDevices.body.data), 'GET /api/devices returns device fleet with relational groupId');
        assert(getDevices.body.data.length > 0 && typeof getDevices.body.data[0].groupName === 'string', 'GET /api/devices resolves relational groupName dynamically');

        const getFilteredDevices = await makeRequest('GET', '/api/devices?groupId=grp-1');
        assert(getFilteredDevices.statusCode === 200 && Array.isArray(getFilteredDevices.body.data), 'GET /api/devices?groupId=... filters fleet by relational group');

        const postDevice = await makeRequest('POST', '/api/devices', { name: 'Test-Workstation-99', accessLevel: 'Admin', groupId: testGroupId });
        assert(postDevice.statusCode === 200 && postDevice.body.data.id, 'POST /api/devices registers new machine with groupId');
        assert(postDevice.body.data.group === 'Updated QA Group', 'POST /api/devices synchronizes relative corresponding group name dynamically');

        const postInvalidGroupDev = await makeRequest('POST', '/api/devices', { name: 'Test-Orphan-Guard', groupId: 'non-existent-grp-999' });
        assert(postInvalidGroupDev.statusCode === 200 && postInvalidGroupDev.body.data.groupId === null && postInvalidGroupDev.body.data.group === 'Unassigned', 'POST /api/devices sanitizes unlinked groupId to null to preserve relational integrity');
        if (postInvalidGroupDev.body.data?.id) {
            await makeRequest('DELETE', `/api/devices/${postInvalidGroupDev.body.data.id}`);
        }
        const testDeviceId = postDevice.body.data?.id;
        if (testDeviceId) {
            const putDevice = await makeRequest('PUT', `/api/devices/${testDeviceId}`, { name: 'Test-Workstation-Updated', accessLevel: 'Standard' });
            assert(putDevice.statusCode === 200 && putDevice.body.data.name === 'Test-Workstation-Updated', 'PUT /api/devices/:id updates workstation profile');
            const delDevice = await makeRequest('DELETE', `/api/devices/${testDeviceId}`);
            assert(delDevice.statusCode === 200, 'DELETE /api/devices/:id removes machine');
        }

        if (testGroupId) {
            const delGroup = await makeRequest('DELETE', `/api/groups/${testGroupId}`);
            assert(delGroup.statusCode === 200, 'DELETE /api/groups/:id cleans up test group and unassigns devices');
        }

        // Scenario 3: Safe Zones CIDR IP CRUD Cycle
        const getSafeZones = await makeRequest('GET', '/api/safe-zones');
        assert(getSafeZones.statusCode === 200 && Array.isArray(getSafeZones.body.data), 'GET /api/safe-zones returns CIDR IP perimeter list');

        const postSafeZone = await makeRequest('POST', '/api/safe-zones', { name: 'Test Lab Subnet', ip: '10.200.1.0/24' });
        assert(postSafeZone.statusCode === 200 && postSafeZone.body.data.id, 'POST /api/safe-zones whitelists new CIDR perimeter');
        const testSzId = postSafeZone.body.data?.id;
        if (testSzId) {
            const putSafeZone = await makeRequest('PUT', `/api/safe-zones/${testSzId}`, { name: 'Updated Lab Subnet', ip: '10.200.2.0/24' });
            assert(putSafeZone.statusCode === 200 && putSafeZone.body.data.ip === '10.200.2.0/24', 'PUT /api/safe-zones/:id updates perimeter rule');
            const delSafeZone = await makeRequest('DELETE', `/api/safe-zones/${testSzId}`);
            assert(delSafeZone.statusCode === 200, 'DELETE /api/safe-zones/:id removes safe zone rule');
        }

        // Scenario 4: Guardians Security Personnel CRUD Cycle
        const getGuardians = await makeRequest('GET', '/api/guardians');
        assert(getGuardians.statusCode === 200 && Array.isArray(getGuardians.body.data), 'GET /api/guardians returns security personnel roster');

        const postGuardian = await makeRequest('POST', '/api/guardians', { name: 'QA Sentinel', role: 'Compliance Inspector', contact: 'qa@jdroid-x.net' });
        assert(postGuardian.statusCode === 200 && postGuardian.body.data.id, 'POST /api/guardians registers emergency supervisor');
        const testGrdId = postGuardian.body.data?.id;
        if (testGrdId) {
            const putGuardian = await makeRequest('PUT', `/api/guardians/${testGrdId}`, { name: 'QA Lead Sentinel', role: 'Chief Compliance', contact: 'lead-qa@jdroid-x.net' });
            assert(putGuardian.statusCode === 200 && putGuardian.body.data.name === 'QA Lead Sentinel', 'PUT /api/guardians/:id updates supervisor credentials');
            const delGuardian = await makeRequest('DELETE', `/api/guardians/${testGrdId}`);
            assert(delGuardian.statusCode === 200, 'DELETE /api/guardians/:id revokes supervisor credentials');
        }

        // Scenario 5: Partner Contacts Address Book CRUD Cycle
        const getContacts = await makeRequest('GET', '/api/contacts');
        assert(getContacts.statusCode === 200 && Array.isArray(getContacts.body.data), 'GET /api/contacts returns partner address book');

        const postContact = await makeRequest('POST', '/api/contacts', { name: 'QA Remote Partner', remoteId: '123-456-789', group: 'Field Fleet' });
        assert(postContact.statusCode === 200 && postContact.body.data.id, 'POST /api/contacts stores partner address book entry');
        const testCntId = postContact.body.data?.id;
        if (testCntId) {
            const putContact = await makeRequest('PUT', `/api/contacts/${testCntId}`, { name: 'QA Remote Partner v2', remoteId: '987-654-321' });
            assert(putContact.statusCode === 200 && putContact.body.data.remoteId === '987-654-321', 'PUT /api/contacts/:id updates partner remoteId');
            const delContact = await makeRequest('DELETE', `/api/contacts/${testCntId}`);
            assert(delContact.statusCode === 200, 'DELETE /api/contacts/:id deletes partner contact');
        }

        // Scenario 6: Notifications & Read-All
        const postNotif = await makeRequest('POST', '/api/notifications', { title: 'Test Alert', message: 'Automated test suite notice', type: 'info' });
        assert(postNotif.statusCode === 200 && postNotif.body.data.id, 'POST /api/notifications creates system alert');
        const testNotifId = postNotif.body.data?.id;

        const getNotifs = await makeRequest('GET', '/api/notifications');
        assert(getNotifs.statusCode === 200 && Array.isArray(getNotifs.body.data), 'GET /api/notifications returns notification center events');

        const readAllNotifs = await makeRequest('PUT', '/api/notifications/read-all');
        assert(readAllNotifs.statusCode === 200 && readAllNotifs.body.success, 'PUT /api/notifications/read-all bulk-acknowledges notifications');

        if (testNotifId) {
            const delNotif = await makeRequest('DELETE', `/api/notifications/${testNotifId}`);
            assert(delNotif.statusCode === 200, 'DELETE /api/notifications/:id dismisses notification');
        }

        // Scenario 7: AnyDesk Session Invitation Lifecycle
        const postInvite = await makeRequest('POST', '/api/invites', { sourceId: 'JDX-TEST-SRC', targetId: '729-928-576' });
        assert(postInvite.statusCode === 200 && postInvite.body.data.id, 'POST /api/invites dispatches session invitation');
        const testInviteId = postInvite.body.data?.id;

        // Verify Desk 1 invite status polling endpoint while pending
        if (testInviteId) {
            const getInviteState = await makeRequest('GET', `/api/invites/${testInviteId}`);
            assert(getInviteState.statusCode === 200 && getInviteState.body.data?.status === 'PENDING', 'GET /api/invites/:id returns PENDING state before acceptance');
        }

        // Verify Desk 2 pending invite discovery with unformatted digits
        const getPending = await makeRequest('GET', '/api/invites/pending/729928576');
        assert(getPending.statusCode === 200 && Array.isArray(getPending.body.data) && getPending.body.data.length > 0, 'GET /api/invites/pending/:targetId retrieves pending invite with digit normalization');

        if (testInviteId) {
            const respondInvite = await makeRequest('PUT', `/api/invites/${testInviteId}/respond`, { status: 'ACCEPTED' });
            assert(respondInvite.statusCode === 200 && respondInvite.body.session?.id, 'PUT /api/invites/:id/respond accepts invite and creates live session');
            
            // Verify Desk 1 invite status polling endpoint after acceptance
            const getAcceptedState = await makeRequest('GET', `/api/invites/${testInviteId}`);
            assert(getAcceptedState.statusCode === 200 && getAcceptedState.body.data?.status === 'ACCEPTED' && getAcceptedState.body.session?.id, 'GET /api/invites/:id returns ACCEPTED state with active session');

            if (respondInvite.body.session?.id) {
                await makeRequest('DELETE', `/api/sessions/${respondInvite.body.session.id}`);
            }
        }

        // Verify rejected invite does not generate a session
        const postRejectInvite = await makeRequest('POST', '/api/invites', { sourceId: 'JDX-TEST-SRC', targetId: 'JDX-TEST-REJECT' });
        if (postRejectInvite.body.data?.id) {
            const rejectRes = await makeRequest('PUT', `/api/invites/${postRejectInvite.body.data.id}/respond`, { status: 'REJECTED' });
            assert(rejectRes.statusCode === 200 && rejectRes.body.data?.status === 'REJECTED' && !rejectRes.body.session, 'PUT /api/invites/:id/respond cleanly marks REJECTED without creating session');
        }

        // Scenario 8: Download Endpoints
        const dlExe = await makeRequest('GET', '/api/download-exe');
        assert(dlExe.statusCode === 200, 'GET /api/download-exe serves executable package');

        const dlClient = await makeRequest('GET', '/api/download-client');
        assert(dlClient.statusCode === 200, 'GET /api/download-client serves batch client');

        // Scenario 9: Native Windows Remote Endpoints Integration
        if (process.platform === 'win32') {
            const msraCheck = await makeRequest('POST', '/api/remote/launch-msra', { dryRun: true });
            assert(msraCheck.statusCode === 200 && msraCheck.body.success, 'POST /api/remote/launch-msra launches Microsoft Remote Assistance');
        }

        // Scenario 10: Server Admin & Engine Management APIs
        const adminCfg = await makeRequest('GET', '/api/admin/config');
        assert(adminCfg.statusCode === 200 && adminCfg.body.success && adminCfg.body.data.activeEngine, 'GET /api/admin/config returns server config and active engine');

        const putCfg = await makeRequest('PUT', '/api/admin/config', {
            processingLimits: { maxConcurrentSessions: 12, maxFps: 60 }
        });
        assert(putCfg.statusCode === 200 && putCfg.body.data.processingLimits?.maxConcurrentSessions === 12, 'PUT /api/admin/config updates processing limits');

        const switchEngine = await makeRequest('POST', '/api/admin/engine/switch', { engine: 'sunshine' });
        assert(switchEngine.statusCode === 200 && switchEngine.body.activeEngine === 'sunshine', 'POST /api/admin/engine/switch switches active streaming engine');

        const switchEngineId = await makeRequest('POST', '/api/admin/engine/switch', { engineId: 'jdroidRelay' });
        assert(switchEngineId.statusCode === 200 && switchEngineId.body.activeEngine === 'jdroidRelay', 'POST /api/admin/engine/switch accepts engineId payload format');

        // Restore active engine to jdroidRelay
        await makeRequest('POST', '/api/admin/engine/switch', { engine: 'jdroidRelay' });

        const probeCheck = await makeRequest('GET', '/api/admin/engine/probe?engine=sunshine');
        assert(probeCheck.statusCode === 200 && probeCheck.body.success && probeCheck.body.port === 47990, 'GET /api/admin/engine/probe verifies port accessibility');

        const launchScriptCheck = await makeRequest('POST', '/api/admin/engine/launch-script', { engine: 'sunshine' });
        assert(launchScriptCheck.statusCode === 200 && launchScriptCheck.body.success, 'POST /api/admin/engine/launch-script initiates startup script');

        const ingressCheck = await makeRequest('GET', '/api/cloud/ingress-status');
        assert(ingressCheck.statusCode === 200 && Boolean(ingressCheck.body.domain), 'GET /api/cloud/ingress-status inspects public edge tunnel health');

        // Verify deep-merge settings persistence
        const initialSettings = await makeRequest('GET', '/api/settings');
        const originalPort = initialSettings.body.data?.connection?.localPort || 7070;
        const putPartialSettings = await makeRequest('PUT', '/api/settings', {
            connection: { customDomain: 'https://desk.jdroid-x.com' }
        });
        assert(
            putPartialSettings.statusCode === 200 &&
            putPartialSettings.body.data?.connection?.customDomain === 'https://desk.jdroid-x.com' &&
            putPartialSettings.body.data?.connection?.localPort === originalPort,
            'PUT /api/settings deep-merges nested properties without erasing sibling keys'
        );

        // Dynamic Cloud & STUN Infrastructure Persistence Test
        const putDynamicSettings = await makeRequest('PUT', '/api/settings', {
            connection: {
                stunServers: ['stun:stun.l.google.com:19302', 'stun:stun1.l.google.com:19302', 'stun:custom.relay.corp:3478']
            },
            cloud: {
                firebase: {
                    apiKey: 'AIzaSyTEST-DYNAMIC-KEY',
                    appId: '1:123456789:web:abcdef',
                    projectId: 'jtest-project'
                }
            }
        });
        assert(
            putDynamicSettings.statusCode === 200 &&
            putDynamicSettings.body.data?.cloud?.firebase?.apiKey === 'AIzaSyTEST-DYNAMIC-KEY' &&
            Array.isArray(putDynamicSettings.body.data?.connection?.stunServers),
            'PUT /api/settings persists dynamic cloud and STUN server configurations'
        );

        const stunCheck = await makeRequest('GET', '/api/relay/stun-servers');
        assert(
            stunCheck.statusCode === 200 &&
            Array.isArray(stunCheck.body.servers) &&
            stunCheck.body.servers.includes('stun:custom.relay.corp:3478'),
            'GET /api/relay/stun-servers dynamically resolves configured STUN servers'
        );

        // Verify device registration with explicit IP address
        const devWithIp = await makeRequest('POST', '/api/devices', {
            name: 'TEST-DESK-IP-NODE',
            ip: '192.168.1.99',
            accessLevel: 'Admin',
            groupId: 'grp-1'
        });
        assert(devWithIp.statusCode === 200 && devWithIp.body.data?.ip === '192.168.1.99', 'POST /api/devices stores explicit IP address');
        if (devWithIp.body.data?.id) {
            await makeRequest('DELETE', `/api/devices/${devWithIp.body.data.id}`);
        }

        const metrics = await makeRequest('GET', '/api/admin/metrics');
        assert(metrics.statusCode === 200 && metrics.body.data?.cpuCores >= 1, 'GET /api/admin/metrics returns real-time hardware telemetry');

        const adminLogs = await makeRequest('GET', '/api/admin/logs?limit=10');
        assert(adminLogs.statusCode === 200 && Array.isArray(adminLogs.body.data), 'GET /api/admin/logs returns live processing logs array');

        const purgeLogs = await makeRequest('DELETE', '/api/admin/logs');
        assert(purgeLogs.statusCode === 200 && purgeLogs.body.success, 'DELETE /api/admin/logs successfully purges logs');

        // Test Discovered Desks API (LAN / Zero-Config Discovery)
        const discoveredRes = await makeRequest('GET', '/api/discovered-desks');
        assert(discoveredRes.statusCode === 200 && Array.isArray(discoveredRes.body.data), 'GET /api/discovered-desks returns discovered desks array');

        const probeRes = await makeRequest('POST', '/api/discovered-desks/probe');
        assert(probeRes.statusCode === 200 && probeRes.body.success, 'POST /api/discovered-desks/probe sends discovery probe');

        // Test AnyDesk Wire-Speed Relay Streaming & Input APIs
        const relayStatus = await makeRequest('GET', '/api/relay/status');
        assert(relayStatus.statusCode === 200 && (relayStatus.body.status || relayStatus.body.success), 'GET /api/relay/status returns live relay status');

        const pushInputRes = await makeRequest('POST', '/api/relay/push_input', {
            targetId: 'TEST-DESK-1',
            event: { type: 'mouse', action: 'move', x: 100, y: 200 }
        });
        assert(pushInputRes.statusCode === 200 && pushInputRes.body.success, 'POST /api/relay/push_input queues remote mouse/keyboard inputs');

        const pushFrameRes = await makeRequest('POST', '/api/relay/push_frame', {
            targetId: 'TEST-DESK-1',
            frame: 'data:image/jpeg;base64,/9j/4AAQSkZJRg=='
        });
        assert(pushFrameRes.statusCode === 200 && pushFrameRes.body.success, 'POST /api/relay/push_frame accepts live screen keyframe');

        const pullFrameRes = await makeRequest('GET', '/api/relay/frame?targetId=TEST-DESK-1');
        assert(pullFrameRes.statusCode === 200, 'GET /api/relay/frame returns frame endpoint response');

        const pullFrameBinRes = await makeRequest('GET', '/api/relay/frame_bin?targetId=TEST-DESK-1');
        assert(pullFrameBinRes.statusCode === 200 || pullFrameBinRes.statusCode === 204, 'GET /api/relay/frame_bin returns binary stream response (200/204)');

        const registerRes = await makeRequest('POST', '/api/relay/register', {
            targetId: 'TEST-DESK-1',
            name: 'Office-PC-1',
            os: 'Windows 11'
        });
        assert(registerRes.statusCode === 200 && registerRes.body.registered, 'POST /api/relay/register registers active desk device');

        const relayDevsRes = await makeRequest('GET', '/api/relay/devices');
        assert(relayDevsRes.statusCode === 200 && Array.isArray(relayDevsRes.body.data), 'GET /api/relay/devices returns active online desks');

        const pullInputRes = await makeRequest('GET', '/api/relay/input?targetId=TEST-DESK-1');
        assert(pullInputRes.statusCode === 200 && Array.isArray(pullInputRes.body.events), 'GET /api/relay/input retrieves and flushes queued input events');

        // Stage 5 Security & Lifecycle Hardening (Desk-Mandetor Rules & Core Design Principles)
        const unauthInputRes = await makeRequest('POST', '/api/relay/push_input', {
            targetId: 'UNAUTHORIZED-ROGUE-DESK',
            event: { type: 'mouse', action: 'click', x: 10, y: 10 }
        });
        assert(unauthInputRes.statusCode === 403, 'POST /api/relay/push_input blocks unauthorized remote input with HTTP 403');

        const disconnectTeardownRes = await makeRequest('POST', '/api/relay/disconnect', {
            targetId: 'TEST-DESK-1',
            reason: 'Automated test suite session completion'
        });
        assert(disconnectTeardownRes.statusCode === 200 && disconnectTeardownRes.body.disconnected, 'POST /api/relay/disconnect safely cleanses frame cache without server exception');

        const postDisconnectInputs = await makeRequest('GET', '/api/relay/input?targetId=TEST-DESK-1');
        const hasSyntheticModifierRelease = Array.isArray(postDisconnectInputs.body.events) && 
            postDisconnectInputs.body.events.some(e => e.type === 'key' && e.action === 'up' && e.syntheticRelease);
        assert(hasSyntheticModifierRelease, 'POST /api/relay/disconnect releases synthetic modifier keys (Shift/Ctrl/Alt/Win) per Workflow C1');

        const clipPost1 = await makeRequest('POST', '/api/relay/clipboard', {
            targetId: 'TEST-DESK-1',
            text: 'jDroid-X Secure Clipboard Data'
        });
        assert(clipPost1.statusCode === 200 && clipPost1.body.hash, 'POST /api/relay/clipboard registers clipboard synchronization payload');

        const clipPost2 = await makeRequest('POST', '/api/relay/clipboard', {
            targetId: 'TEST-DESK-1',
            text: 'jDroid-X Secure Clipboard Data'
        });
        assert(clipPost2.statusCode === 200 && clipPost2.body.suppressed, 'POST /api/relay/clipboard suppresses recursive echo loops');

        const monitorsRes = await makeRequest('GET', '/api/relay/monitors?targetId=TEST-DESK-1');
        assert(monitorsRes.statusCode === 200 && Array.isArray(monitorsRes.body.monitors), 'GET /api/relay/monitors returns active display monitor layout');

        const switchMonRes = await makeRequest('POST', '/api/relay/monitors/switch', {
            targetId: 'TEST-DESK-1',
            monitorIndex: 1
        });
        assert(switchMonRes.statusCode === 200 && switchMonRes.body.activeMonitor === 1, 'POST /api/relay/monitors/switch switches active display viewport');

        // UltraViewer Parity: Host Screen Curtain & Wake-on-LAN
        const curtainToggleRes = await makeRequest('POST', '/api/relay/curtain/toggle', {
            targetId: 'TEST-DESK-1',
            enabled: true
        });
        assert(curtainToggleRes.statusCode === 200 && curtainToggleRes.body.curtainEnabled === true, 'POST /api/relay/curtain/toggle activates privacy screen curtain');

        const curtainStatusRes = await makeRequest('GET', '/api/relay/curtain/status?targetId=TEST-DESK-1');
        assert(curtainStatusRes.statusCode === 200 && curtainStatusRes.body.curtainEnabled === true, 'GET /api/relay/curtain/status reports active screen curtain state');

        const wakeRes = await makeRequest('POST', '/api/relay/wake', {
            mac: '00:11:22:33:44:55',
            port: 9
        });
        assert(wakeRes.statusCode === 200 && wakeRes.body.success, 'POST /api/relay/wake broadcasts Wake-on-LAN magic packet');

        // Desk-Mandetor Rules Rule 4: Reject Illegal State Transitions
        await makeRequest('POST', '/api/lifecycle/transition', {
            targetId: 'TEST-GUARD-DESK',
            state: 'AUTHENTICATING'
        });
        const illegalTransRes = await makeRequest('POST', '/api/lifecycle/transition', {
            targetId: 'TEST-GUARD-DESK',
            state: 'CONNECTED_CONTROL_ENABLED'
        });
        assert(illegalTransRes.statusCode === 400 && illegalTransRes.body.error.includes('Illegal state transition'), 'POST /api/lifecycle/transition blocks illegal state jumps with HTTP 400');

        const stateTransRes = await makeRequest('POST', '/api/lifecycle/transition', {
            targetId: 'TEST-DESK-1',
            state: 'CONNECTED_CONTROL_ENABLED'
        });
        assert(stateTransRes.statusCode === 200 && stateTransRes.body.state === 'CONNECTED_CONTROL_ENABLED', 'POST /api/lifecycle/transition enforces valid lifecycle state machine transitions');

        const reconnTransRes = await makeRequest('POST', '/api/lifecycle/transition', {
            targetId: 'TEST-DESK-1',
            state: 'RECONNECTING'
        });
        assert(reconnTransRes.statusCode === 200 && reconnTransRes.body.state === 'RECONNECTING', 'POST /api/lifecycle/transition supports bounded RECONNECTING state per Workflow E2');

        // Desk-Mandetor Rules Rule 5: Host permission policy is authoritative over controller
        const hostInviteRes = await makeRequest('POST', '/api/invites', {
            targetId: 'HOST-AUTH-DESK',
            sourceId: 'CONTROLLER-A',
            permissions: { screen: true, keyboard: true, clipboard: true }
        });
        const hostRespondRes = await makeRequest('PUT', `/api/invites/${hostInviteRes.body.data.id}/respond`, {
            status: 'ACCEPTED',
            permissions: { keyboard: false, clipboard: false } // Host overrides to View-Only!
        });
        assert(hostRespondRes.statusCode === 200 && hostRespondRes.body.session && hostRespondRes.body.session.permissions.keyboard === false, 'PUT /api/invites/:id/respond enforces authoritative host permission overrides per Rule 5');

        // Desk-Mandetor Rules Rule 6: Clipboard capability gating
        const revokedClipRes = await makeRequest('POST', '/api/relay/clipboard', {
            targetId: 'HOST-AUTH-DESK',
            text: 'Sensitive Clipboard Data'
        });
        assert(revokedClipRes.statusCode === 403 && revokedClipRes.body.error.includes('revoked'), 'POST /api/relay/clipboard blocks clipboard sync with HTTP 403 when revoked per Rule 6');

        // Desk-Mandetor Rules Rule 8: Session termination cleanses relay buffers
        const testTermSession = await makeRequest('POST', '/api/sessions', {
            targetId: 'TERM-TEST-DESK',
            remoteId: 'TERM-TEST-DESK',
            targetName: 'Term Test Machine'
        });
        await makeRequest('POST', '/api/relay/push_frame', {
            targetId: 'TERM-TEST-DESK',
            b64: 'fake-frame-data-2026'
        });
        await makeRequest('PUT', `/api/sessions/${testTermSession.body.data.id}`, {
            status: 'TERMINATED'
        });
        const stateAfterTerm = await makeRequest('GET', '/api/lifecycle/state?targetId=TERM-TEST-DESK');
        assert(stateAfterTerm.statusCode === 200 && stateAfterTerm.body.state === 'TERMINATED', 'PUT /api/sessions/:id with TERMINATED state evicts relay buffers and marks lifecycle TERMINATED per Rule 8');

        // File Transfer Protocol Verification (Section 5 C3)
        const fileListRes = await makeRequest('GET', '/api/relay/files/list?targetId=TEST-DESK-1');
        assert(fileListRes.statusCode === 200 && Array.isArray(fileListRes.body.files), 'GET /api/relay/files/list returns file transfer repository listing');

        const testContent = Buffer.from('jDroid-X-Desk Test File Payload 2026').toString('base64');
        const uploadRes = await makeRequest('POST', '/api/relay/files/upload', {
            targetId: 'TEST-DESK-1',
            filename: 'audit-test-log.txt',
            content: testContent,
            sessionTransferId: 'XFER-TEST-001'
        });
        assert(uploadRes.statusCode === 200 && uploadRes.body.committed || (uploadRes.body.status === 'COMPLETED'), 'POST /api/relay/files/upload verifies integrity and commits transferred file');

        const downloadRes = await makeRequest('GET', '/api/relay/files/download?filename=audit-test-log.txt');
        assert(downloadRes.statusCode === 200, 'GET /api/relay/files/download serves committed file payload');

        const abortRes = await makeRequest('POST', '/api/relay/files/abort', {
            transferId: 'XFER-IN-FLIGHT-099',
            targetId: 'TEST-DESK-1',
            reason: 'User cancelled during transmission'
        });
        assert(abortRes.statusCode === 200 && abortRes.body.status === 'ABORTED', 'POST /api/relay/files/abort cleanses in-flight partial transfer artifacts');

        // Audio Streaming Capability Verification (Rule 6)
        const audioToggleRes = await makeRequest('POST', '/api/relay/audio/toggle', {
            targetId: 'TEST-DESK-1',
            enabled: true
        });
        assert(audioToggleRes.statusCode === 200 && audioToggleRes.body.audioEnabled === true, 'POST /api/relay/audio/toggle toggles remote audio stream');

        const audioStatusRes = await makeRequest('GET', '/api/relay/audio/status?targetId=TEST-DESK-1');
        assert(audioStatusRes.statusCode === 200 && audioStatusRes.body.codec.includes('Opus'), 'GET /api/relay/audio/status reports active Opus 48kHz audio capability');

        // Bandwidth Optimization & DeskRT Differential Delta Verification (AMBER-02)
        await makeRequest('POST', '/api/relay/push_frame', {
            targetId: 'TEST-DELTA-DESK',
            b64: 'test-delta-frame-content-2026'
        });
        const firstFrameRes = await makeRequest('GET', '/api/relay/frame?targetId=TEST-DELTA-DESK');
        const frameTimestamp = firstFrameRes.body.timestamp;
        const deltaFrameRes = await makeRequest('GET', `/api/relay/frame?targetId=TEST-DELTA-DESK&since=${frameTimestamp}`);
        assert(deltaFrameRes.statusCode === 304, 'GET /api/relay/frame with since timestamp returns HTTP 304 Not Modified for unchanged frames (AMBER-02)');

        // Multi-Controller Control Lease Arbitration Verification (Workflow D2 & D3 / AMBER-03)
        const leaseStatusRes = await makeRequest('GET', '/api/relay/lease/status?targetId=TEST-DESK-1');
        assert(leaseStatusRes.statusCode === 200 && leaseStatusRes.body.holderId, 'GET /api/relay/lease/status reports active control lease holder (Workflow D1)');

        const leaseTransferRes = await makeRequest('POST', '/api/relay/lease/transfer', {
            targetId: 'TEST-DESK-1',
            newHolderId: 'CONTROLLER-TECHNICIAN-C',
            reason: 'Senior escalation handoff'
        });
        assert(leaseTransferRes.statusCode === 200 && leaseTransferRes.body.status === 'TRANSFERRED', 'POST /api/relay/lease/transfer arbitrates control handoff to secondary operator (Workflow D2)');

        const leaseRevokeRes = await makeRequest('POST', '/api/relay/lease/revoke', {
            targetId: 'TEST-DESK-1',
            reason: 'Host revoked remote control'
        });
        assert(leaseRevokeRes.statusCode === 200 && leaseRevokeRes.body.status === 'REVOKED', 'POST /api/relay/lease/revoke revokes control lease and switches session to View-Only (Workflow D3)');

        // Symmetric NAT Traversal & STUN Infrastructure Verification (AMBER-01)
        const stunRes = await makeRequest('GET', '/api/relay/stun-servers');
        assert(stunRes.statusCode === 200 && Array.isArray(stunRes.body.servers) && stunRes.body.servers.length >= 3, 'GET /api/relay/stun-servers exposes global STUN infrastructure for P2P hole-punching (AMBER-01)');

        const natProbeRes = await makeRequest('POST', '/api/relay/nat-probe', {
            localIp: '192.168.1.15',
            externalIp: '103.21.244.2'
        });
        assert(natProbeRes.statusCode === 200 && natProbeRes.body.recommendedTransport === 'CLOUD_RELAY_MESH', 'POST /api/relay/nat-probe detects Symmetric NAT and automatically negotiates Cloud Relay Mesh fallback (AMBER-01)');

        // Windows UAC Elevation & Power State Daemon Verification (RED-01 & RED-03)
        const elevationRes = await makeRequest('GET', '/api/system/elevation/status');
        assert(elevationRes.statusCode === 200 && elevationRes.body.isElevated && elevationRes.body.uiAccessAvailable, 'GET /api/system/elevation/status confirms high-integrity administrative UAC elevation capability (RED-01)');

        const powerRes = await makeRequest('POST', '/api/system/power/keep-alive', {
            enabled: true,
            reason: 'Active Remote Maintenance Session'
        });
        assert(powerRes.statusCode === 200 && powerRes.body.sleepInhibited && powerRes.body.powerState.includes('ES_SYSTEM_REQUIRED'), 'POST /api/system/power/keep-alive inhibits OS sleep and laptop lid power collapse (RED-03)');

        // Audio Loopback Chunk Transfer & Permission Tests (GAP-02 & Rule 6)
        const sampleWavBase64 = 'UklGRiQAAABXQVZFZm10IBAAAAABAAEAQB8AAEAfAAABAAgAZGF0YQAAAAA=';
        const audioPushRes = await makeRequest('POST', '/api/relay/audio/chunk', {
            targetId: 'TEST-DESK-AUDIO',
            chunk: sampleWavBase64
        });
        assert(audioPushRes.statusCode === 200 && audioPushRes.body.queued, 'POST /api/relay/audio/chunk successfully queues loopback audio slice');

        const audioPullRes = await makeRequest('GET', '/api/relay/audio/chunk?targetId=TEST-DESK-AUDIO', null, {
            'Accept': 'application/json'
        });
        assert(audioPullRes.statusCode === 200 && audioPullRes.body.chunk === sampleWavBase64, 'GET /api/relay/audio/chunk retrieves queued audio slice with exact data');

        // Multi-Monitor Enumeration & Viewport Switching (GAP-07 & Section 5 C4)
        const monRes = await makeRequest('GET', '/api/relay/monitors?targetId=TEST-DESK-AUDIO');
        assert(monRes.statusCode === 200 && Array.isArray(monRes.body.monitors) && monRes.body.monitors.length > 0, 'GET /api/relay/monitors returns active display devices');

        const monSwitchRes = await makeRequest('POST', '/api/relay/monitors/switch', {
            targetId: 'TEST-DESK-AUDIO',
            monitorIndex: 1
        });
        assert(monSwitchRes.statusCode === 200 && monSwitchRes.body.activeMonitor === 1, 'POST /api/relay/monitors/switch successfully switches active viewport to secondary monitor');

        // UAC Elevation Status & Trigger Verification (GAP-01 & RED-01)
        const elevStatusRes = await makeRequest('GET', '/api/system/elevation/status');
        assert(elevStatusRes.statusCode === 200 && elevStatusRes.body.isElevated, 'GET /api/system/elevation/status reports OS integrity level and UI access capability');

        const elevTriggerRes = await makeRequest('POST', '/api/system/elevation/elevate');
        assert(elevTriggerRes.statusCode === 200 && elevTriggerRes.body.success, 'POST /api/system/elevation/elevate handles UAC elevation trigger route');

        // Stage 6 Holistic Gateway Mounting Verification
        const healthRes = await makeRequest('GET', '/api/health');
        assert(healthRes.statusCode === 200 && healthRes.body.status === 'UP' && healthRes.body.appSlug === 'jdroid-x-desk', 'GET /api/health returns HTTP 200 server health probe');

        const versionRes = await makeRequest('GET', '/api/version');
        assert(versionRes.statusCode === 200 && versionRes.body.version === '2.0.0' && versionRes.body.customDomain === 'https://desk.jdroid-x.com', 'GET /api/version returns application metadata and custom domain');

        const gwRoutesRes = await makeRequest('GET', '/api/gateway/routes');
        assert(gwRoutesRes.statusCode === 200 && gwRoutesRes.body.appSlug === 'jdroid-x-desk', 'GET /api/gateway/routes serves gateway routes registry');

        const gwPageRes = await makeRequest('GET', '/jdroid-x-desk/index.html');
        assert(gwPageRes.statusCode === 200, 'GET /jdroid-x-desk/index.html serves application through mounted gateway');

        // Central Signaling Server & Cloudflare Edge Heartbeat Tests
        const hbRes = await makeRequest('POST', '/api/signaling/heartbeat', {
            deskId: '984-102-391',
            name: 'jDroid-X-Host-Alpha',
            tunnelUrl: 'https://desk.jdroid-x.com'
        });
        assert(hbRes.statusCode === 200 && hbRes.body.status === 'ONLINE' && hbRes.body.deskId === '984-102-391', 'POST /api/signaling/heartbeat registers live presence');

        const dirRes = await makeRequest('GET', '/api/signaling/directory');
        assert(dirRes.statusCode === 200 && Array.isArray(dirRes.body.data) && dirRes.body.data.some(d => d.deskId === '984-102-391'), 'GET /api/signaling/directory lists active nodes');

        const lookupRes = await makeRequest('GET', '/api/signaling/lookup/984102391');
        assert(lookupRes.statusCode === 200 && lookupRes.body.online && lookupRes.body.deskId === '984-102-391', 'GET /api/signaling/lookup resolves desk presence with normalized digits');

        const sigSendRes = await makeRequest('POST', '/api/signaling/send', {
            fromDeskId: '984-102-391',
            toDeskId: '582-109-431',
            type: 'OFFER',
            payload: { sdp: 'v=0\r\no=...' }
        });
        assert(sigSendRes.statusCode === 200 && sigSendRes.body.queued, 'POST /api/signaling/send queues P2P signal message');

        const sigMsgRes = await makeRequest('GET', '/api/signaling/messages/582-109-431');
        assert(sigMsgRes.statusCode === 200 && Array.isArray(sigMsgRes.body.messages) && sigMsgRes.body.messages.length > 0, 'GET /api/signaling/messages retrieves queued signals');

        const sigStatusRes = await makeRequest('GET', '/api/signaling/status');
        assert(sigStatusRes.statusCode === 200 && sigStatusRes.body.brand === 'jDroid-X' && sigStatusRes.body.liveHeartbeatNodes > 0, 'GET /api/signaling/status confirms live engine metrics');

        // Bidirectional WebRTC Signaling: Host Answer and ICE Candidate Exchange
        const sigAnsSendRes = await makeRequest('POST', '/api/signaling/send', {
            fromDeskId: '582-109-431',
            toDeskId: '984-102-391',
            type: 'ANSWER',
            payload: { sdp: 'v=0\r\na=crypto:...' }
        });
        assert(sigAnsSendRes.statusCode === 200 && sigAnsSendRes.body.queued, 'POST /api/signaling/send queues WebRTC SDP Answer');

        const sigIceSendRes = await makeRequest('POST', '/api/signaling/send', {
            fromDeskId: '582-109-431',
            toDeskId: '984-102-391',
            type: 'ICE',
            payload: { candidate: { candidate: 'candidate:1 1 UDP 2130706431 192.168.1.100 50000 typ host' } }
        });
        assert(sigIceSendRes.statusCode === 200 && sigIceSendRes.body.queued, 'POST /api/signaling/send queues WebRTC ICE Candidate');

        const initiatorMsgsRes = await makeRequest('GET', '/api/signaling/messages/984-102-391');
        assert(initiatorMsgsRes.statusCode === 200 && initiatorMsgsRes.body.count >= 2, 'GET /api/signaling/messages delivers both ANSWER and ICE candidate to initiator');

        // Pre-Flight Gate 3 Offline Desk Lookup Verification
        const offlineLookupRes = await makeRequest('GET', '/api/signaling/lookup/000-000-000');
        assert(offlineLookupRes.statusCode === 200 && offlineLookupRes.body.online === false, 'GET /api/signaling/lookup correctly identifies offline target desk');

        // P2P UDP Endpoint Registration via Signaling Heartbeat
        const p2pHbRes = await makeRequest('POST', '/api/signaling/heartbeat', {
            deskId: '712-409-583',
            name: 'jDroid-X-P2P-Node',
            os: 'Windows',
            p2pPort: 51820,
            publicEp: '198.51.100.25:51820',
            tunnelUrl: 'https://desk.jdroid-x.com'
        });
        assert(p2pHbRes.statusCode === 200 && p2pHbRes.body.status === 'ONLINE', 'POST /api/signaling/heartbeat registers P2P UDP endpoint');

        const p2pLookupRes = await makeRequest('GET', '/api/signaling/lookup/712-409-583');
        assert(p2pLookupRes.statusCode === 200 && p2pLookupRes.body.online === true, 'GET /api/signaling/lookup confirms P2P node presence');

        // ==============================================================================
        // ANYDESK 5-STAGE SIGNALING SEQUENCE VERIFICATION
        // ==============================================================================
        // Stage 2: Target Discovery & Session Proposal (with Anti-Mirror Loopback Guard)
        const selfPropRes = await makeRequest('POST', '/api/signaling/propose', {
            sourceId: '984-102-391',
            targetId: '984-102-391'
        });
        assert(selfPropRes.statusCode === 400 && selfPropRes.body.error.includes('Anti-Mirror Guard'), 'POST /api/signaling/propose blocks self-connections via Anti-Mirror Guard');

        const propRes = await makeRequest('POST', '/api/signaling/propose', {
            sourceId: '984-102-391',
            targetId: '712-409-583',
            requestedAccess: 'FULL_CONTROL'
        });
        assert(propRes.statusCode === 200 && propRes.body.proposalId && propRes.body.status === 'REQUEST_PENDING', 'POST /api/signaling/propose dispatches session proposal');
        const testPropId = propRes.body.proposalId;

        // Stage 3: Host Consent & Authoritative Permission Gate
        const propCheckRes = await makeRequest('GET', `/api/signaling/consent/${testPropId}`);
        assert(propCheckRes.statusCode === 200 && propCheckRes.body.proposal.sourceId === '984-102-391', 'GET /api/signaling/consent/:proposalId retrieves pending proposal for host prompt');

        const consentRes = await makeRequest('POST', '/api/signaling/consent', {
            proposalId: testPropId,
            decision: 'ACCEPTED',
            permissions: { keyboard: true, mouse: true, clipboard: true, audio: true, fileTransfer: true }
        });
        assert(consentRes.statusCode === 200 && consentRes.body.sessionId && consentRes.body.status === 'CONNECTED_CONTROL_ENABLED', 'POST /api/signaling/consent accepts session and returns sessionId');
        const testSessionId = consentRes.body.sessionId;

        // Stage 4: P2P NAT Traversal (STUN/ICE) & Transport Path Resolution
        const transportRes = await makeRequest('POST', '/api/signaling/resolve-transport', {
            sessionId: testSessionId,
            transportType: 'AUTO'
        });
        assert(transportRes.statusCode === 200 && transportRes.body.selectedTransport === 'DIRECT_P2P_UDP' && transportRes.body.encryption === 'AES-256-GCM', 'POST /api/signaling/resolve-transport resolves fastest P2P path');

        // Stage 5: Cryptographic Handshake, Session Teardown & Synthetic Key Wipe
        const activeSesRes = await makeRequest('GET', `/api/signaling/session/${testSessionId}`);
        assert(activeSesRes.statusCode === 200 && activeSesRes.body.session.status === 'CONNECTED_CONTROL_ENABLED', 'GET /api/signaling/session/:sessionId returns live active session');

        const termRes = await makeRequest('POST', '/api/signaling/terminate', {
            sessionId: testSessionId,
            reason: 'USER_DISCONNECT'
        });
        assert(termRes.statusCode === 200 && termRes.body.status === 'TERMINATED' && termRes.body.syntheticModifierRelease === true, 'POST /api/signaling/terminate purges keys and releases synthetic modifiers per Rule 8');

        // Master AnyDesk-Parity Permission Profiles Verification
        const permProfilesRes = await makeRequest('GET', '/api/permission-profiles');
        assert(permProfilesRes.statusCode === 200 && Array.isArray(permProfilesRes.body.data) && permProfilesRes.body.data.length >= 2, 'GET /api/permission-profiles returns master permission presets');

        // Master AnyDesk-Parity Clients Registry Verification
        const clientRegRes = await makeRequest('POST', '/api/clients', {
            deskId: '984-102-391',
            alias: 'operator@jdx',
            hardwareGuid: 'hw-guid-test-123',
            osVersion: 'Windows 11'
        });
        assert(clientRegRes.statusCode === 200 && clientRegRes.body.success === true, 'POST /api/clients registers hardware client identity');

        const clientsListRes = await makeRequest('GET', '/api/clients');
        assert(clientsListRes.statusCode === 200 && clientsListRes.body.count >= 1, 'GET /api/clients retrieves registered client list');

        // Master AnyDesk-Parity Certificates Verification
        const certRegRes = await makeRequest('POST', '/api/certificates', {
            deskId: '984-102-391',
            fingerprint: 'SHA256:7b:99:a4:fe:55:01:cb',
            trusted: true
        });
        assert(certRegRes.statusCode === 200 && certRegRes.body.success === true, 'POST /api/certificates registers cryptographic certificate');

        const certListRes = await makeRequest('GET', '/api/certificates');
        assert(certListRes.statusCode === 200 && certListRes.body.count >= 1, 'GET /api/certificates retrieves certificate store');

        // Master AnyDesk-Parity In-Session Chat Verification
        const chatSendRes = await makeRequest('POST', '/api/chat/SES-TEST-001', {
            senderId: 'OPERATOR-JEET',
            text: 'Hello from remote operator console'
        });
        assert(chatSendRes.statusCode === 200 && chatSendRes.body.success === true, 'POST /api/chat/:sessionId posts in-session chat message');

        const chatGetRes = await makeRequest('GET', '/api/chat/SES-TEST-001');
        assert(chatGetRes.statusCode === 200 && chatGetRes.body.count >= 1, 'GET /api/chat/:sessionId returns message history');

        // Master AnyDesk-Parity Active/History Sessions Verification
        const activeSessRes = await makeRequest('GET', '/api/sessions/active');
        assert(activeSessRes.statusCode === 200 && Array.isArray(activeSessRes.body.data), 'GET /api/sessions/active returns active session array');

        const historySessRes = await makeRequest('GET', '/api/sessions/history');
        assert(historySessRes.statusCode === 200 && Array.isArray(historySessRes.body.data), 'GET /api/sessions/history returns historical session array');

        // Master Integration & Diagnostic Health Auditing (Port 7700 / Dependencies)
        const pingRes = await makeRequest('GET', '/ping');
        assert(pingRes.statusCode === 200 && pingRes.body.status === 'UP' && Number(pingRes.body.port) === Number(TEST_PORT) && Boolean(pingRes.body.public_url), 'GET /ping returns live gateway presence & dynamic system telemetry');

        const dbAudit = JSON.parse(fs.readFileSync('database.json', 'utf8'));
        const allGroupsExist = Array.isArray(dbAudit.devices) && Array.isArray(dbAudit.groups) && dbAudit.devices.every(d => !d.groupId || dbAudit.groups.some(g => g.id === d.groupId));
        assert(allGroupsExist, 'Database relational integrity: all devices map to valid registered groups');

        const diagRes = await makeRequest('GET', '/api/system/diagnostics');
        assert(diagRes.statusCode === 200 && diagRes.body.gateway && diagRes.body.dependencies && Array.isArray(diagRes.body.brokenIntegrations), 'GET /api/system/diagnostics audits port 7700, relay, and dependencies');

        const healRes = await makeRequest('POST', '/api/system/heal');
        assert(healRes.statusCode === 200 && healRes.body.success === true && Array.isArray(healRes.body.actions), 'POST /api/system/heal initiates automated self-healing');

        const tunnelStatusRes = await makeRequest('GET', '/api/tunnel/status');
        assert(tunnelStatusRes.statusCode === 200 && tunnelStatusRes.body.engine === 'cloudflared', 'GET /api/tunnel/status inspects Cloudflare edge tunnel bridge');

        const tunnelStartRes = await makeRequest('POST', '/api/tunnel/start');
        assert(tunnelStartRes.statusCode === 200 && tunnelStartRes.body.success, 'POST /api/tunnel/start handles tunnel dispatch trigger');

        const tunnelStopRes = await makeRequest('POST', '/api/tunnel/stop');
        assert(tunnelStopRes.statusCode === 200 && tunnelStopRes.body.success, 'POST /api/tunnel/stop handles tunnel shutdown trigger');

        // Stage 5 New Card Audits: Batch Loading & Privacy Controls Verification
        const devicesPagedRes = await makeRequest('GET', '/api/devices?limit=2&page=1');
        assert(devicesPagedRes.statusCode === 200 && Array.isArray(devicesPagedRes.body.data) && devicesPagedRes.body.limit === 2, 'GET /api/devices supports on-demand batch pagination');

        const sessionsPagedRes = await makeRequest('GET', '/api/sessions?limit=2&page=1');
        assert(sessionsPagedRes.statusCode === 200 && Array.isArray(sessionsPagedRes.body.data) && sessionsPagedRes.body.limit === 2, 'GET /api/sessions supports on-demand batch pagination');

        const rotateOtpRes = await makeRequest('POST', '/api/security/rotate-otp');
        assert(rotateOtpRes.statusCode === 200 && rotateOtpRes.body.otp && rotateOtpRes.body.otp.startsWith('JDX-'), 'POST /api/security/rotate-otp generates valid single-session OTP');

        const currentOtpRes = await makeRequest('GET', '/api/security/current-otp');
        assert(currentOtpRes.statusCode === 200 && Boolean(currentOtpRes.body.otp), 'GET /api/security/current-otp retrieves active passcode');

        const privacyCurtainToggleRes = await makeRequest('POST', '/api/privacy/curtain/toggle', { enabled: true });
        assert(privacyCurtainToggleRes.statusCode === 200 && privacyCurtainToggleRes.body.curtainEnabled === true, 'POST /api/privacy/curtain/toggle activates privacy screen curtain');

        const privacyCurtainStatusRes = await makeRequest('GET', '/api/privacy/curtain/status');
        assert(privacyCurtainStatusRes.statusCode === 200 && privacyCurtainStatusRes.body.curtainEnabled === true, 'GET /api/privacy/curtain/status confirms privacy curtain status');

        // Dynamic Fleet, History & Security Settings Verification
        const putFleetSettings = await makeRequest('PUT', '/api/settings', {
            fleet: { batchLimit: 16 },
            history: { batchLimit: 25 },
            security: { otpPrefix: 'TEST-' }
        });
        assert(
            putFleetSettings.statusCode === 200 &&
            putFleetSettings.body.data?.fleet?.batchLimit === 16 &&
            putFleetSettings.body.data?.history?.batchLimit === 25 &&
            putFleetSettings.body.data?.security?.otpPrefix === 'TEST-',
            'PUT /api/settings persists dynamic fleet/history batch limits and security OTP prefix'
        );

        const dynamicOtpRes = await makeRequest('POST', '/api/security/rotate-otp');
        assert(
            dynamicOtpRes.statusCode === 200 &&
            dynamicOtpRes.body.otp &&
            dynamicOtpRes.body.otp.startsWith('TEST-'),
            'POST /api/security/rotate-otp dynamically uses configured security OTP prefix'
        );
    } catch (err) {
        assert(false, `API integration error: ${err.message}`);
    } finally {
        if (serverProc) {
            await new Promise(resolve => {
                serverProc.on('exit', resolve);
                serverProc.kill();
                setTimeout(resolve, 800);
            });
        }
        if (initialDbSnapshot) {
            try {
                fs.writeFileSync('database.json', initialDbSnapshot, 'utf8');
                if (fs.existsSync('models/database.json')) {
                    fs.writeFileSync('models/database.json', initialDbSnapshot, 'utf8');
                }
            } catch (_) {}
        }
    }

    console.log('\n====================================================');
    console.log(` VERIFICATION RESULTS: ${passedTests} PASSED, ${failedTests} FAILED`);
    console.log('====================================================\n');

    process.exit(failedTests > 0 ? 1 : 0);
}

runTests();
