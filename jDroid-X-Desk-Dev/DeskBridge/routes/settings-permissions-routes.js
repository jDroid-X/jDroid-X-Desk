/**
 * jDroid-X-Desk | Modular Permission Profiles & Clients Sub-Router
 * Extracted from controllers/server-controller.js for OOPS MVC modularity.
 */
function registerSettingsPermissionRoutes(app, dbContext) {
    const { readDB, writeDB } = dbContext;

    app.get('/api/permission-profiles', (req, res) => {
        const db = readDB();
        res.json({ success: true, data: db.permission_profiles || [] });
    });

    app.post('/api/permission-profiles', (req, res) => {
        const db = readDB();
        const profile = req.body || {};
        if (!profile.id || !profile.name) {
            return res.status(400).json({ success: false, error: 'Permission profile id and name are required' });
        }
        if (!Array.isArray(db.permission_profiles)) db.permission_profiles = [];
        const idx = db.permission_profiles.findIndex(p => p.id === profile.id);
        if (idx >= 0) {
            db.permission_profiles[idx] = { ...db.permission_profiles[idx], ...profile, updatedAt: new Date().toISOString() };
        } else {
            db.permission_profiles.push({ ...profile, createdAt: new Date().toISOString(), updatedAt: new Date().toISOString() });
        }
        writeDB(db);
        res.json({ success: true, data: db.permission_profiles.find(p => p.id === profile.id) });
    });

    app.put('/api/permission-profiles/:id', (req, res) => {
        const db = readDB();
        if (!Array.isArray(db.permission_profiles)) db.permission_profiles = [];
        const idx = db.permission_profiles.findIndex(p => p.id === req.params.id);
        if (idx < 0) {
            return res.status(404).json({ success: false, error: 'Permission profile not found' });
        }
        db.permission_profiles[idx] = { ...db.permission_profiles[idx], ...(req.body || {}), id: req.params.id, updatedAt: new Date().toISOString() };
        writeDB(db);
        res.json({ success: true, data: db.permission_profiles[idx] });
    });

    app.get('/api/clients', (req, res) => {
        const db = readDB();
        res.json({ success: true, count: (db.clients || []).length, data: db.clients || [] });
    });

    app.post('/api/clients', (req, res) => {
        const db = readDB();
        const client = req.body || {};
        if (!client.deskId) {
            return res.status(400).json({ success: false, error: 'deskId is required' });
        }
        if (!Array.isArray(db.clients)) db.clients = [];
        const idx = db.clients.findIndex(c => c.deskId === client.deskId);
        if (idx >= 0) {
            db.clients[idx] = { ...db.clients[idx], ...client, lastSeen: new Date().toISOString() };
        } else {
            db.clients.push({ ...client, firstSeen: new Date().toISOString(), lastSeen: new Date().toISOString() });
        }
        writeDB(db);
        res.json({ success: true, data: client });
    });
}

module.exports = { registerSettingsPermissionRoutes };
