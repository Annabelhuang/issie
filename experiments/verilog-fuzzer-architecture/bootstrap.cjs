const os = require('node:os');
const path = require('node:path');
const root = path.resolve(__dirname, '../..');

// Only the bootstrap configuration is provided. The standalone fixtures use no FS or other IPC.
function bootstrap() {
  return {
    platform: process.platform, arch: process.arch, osRelease: os.release(),
    electronVersion: process.versions.electron || '', chromeVersion: process.versions.chrome || '',
    staticDir: path.join(root, 'static'), cwd: root, userData: '', documents: '',
    isDev: false, hasDebugSwitch: false, hasWSwitch: false, logSwitch: '',
  };
}

module.exports = { bootstrap, root };
