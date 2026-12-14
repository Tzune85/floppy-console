const { spawnSync } = require('node:child_process');

exports.prepare = (_config, context) => {
  const version = context.nextRelease.version;
  if (!/^\d+\.\d+\.\d+$/.test(version)) {
    throw new Error('Expected a stable semantic version: ' + version);
  }

  const result = spawnSync('pwsh', [
    '-NoProfile', '-File', 'scripts/Publish-Release.ps1', '-Version', version
  ], { cwd: context.cwd, stdio: 'inherit' });

  if (result.error) throw result.error;
  if (result.status !== 0) throw new Error('Windows packaging failed: ' + result.status);
};
