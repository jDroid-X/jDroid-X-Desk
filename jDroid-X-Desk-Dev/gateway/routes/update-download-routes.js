/**
 * jDroid-X-Desk | Update & Download Sub-Router
 * Architecture: OOPS MVC Controller Sub-Router
 * Exposes /api/version, /api/update/manifest, and /api/download/* endpoints via UpdateDownloadService.
 */
const { UpdateDownloadService } = require('../services/update-download-service');

function registerUpdateDownloadRoutes(app, deps = {}) {
    const service = deps.updateDownloadService || new UpdateDownloadService({
        rootDir: deps.rootDir,
        dbContext: deps.dbContext
    });

    app.get(['/api/version', '/api/update/manifest'], (req, res) => {
        const proto = req.headers['x-forwarded-proto'] || req.protocol || 'http';
        const host = req.get('host');
        const reqHostBase = host ? `${proto}://${host}` : null;
        res.setHeader('Cache-Control', 'no-cache, no-store, must-revalidate');
        res.status(200).json(service.getVersionMetadata(reqHostBase));
    });

    app.get(['/download', '/download/exe', '/download/native', '/api/download/exe', '/api/download-exe'], (req, res) => {
        const info = service.getExecutableDownloadInfo();
        if (!info.exists) {
            return res.status(404).json({ success: false, error: 'Executable not found on server.' });
        }
        res.setHeader('Cache-Control', 'no-cache, no-store, must-revalidate');
        if (info.sha256) res.setHeader('X-Artifact-Sha256', info.sha256);
        return res.download(info.filePath, info.filename);
    });

    app.get(['/download/bat', '/download/client', '/download/share', '/api/download-client', '/api/download/client', '/api/download/share'], (req, res) => {
        const info = service.getClientScriptDownloadInfo();
        if (!info.exists) {
            return res.status(404).json({ success: false, error: 'Client installer not found.' });
        }
        res.setHeader('Cache-Control', 'no-cache, no-store, must-revalidate');
        return res.download(info.filePath, info.filename);
    });

    return service;
}

module.exports = { registerUpdateDownloadRoutes };
