const assert = require('node:assert/strict');
const path = require('node:path');
const fs = require('node:fs');

const root = path.join(__dirname, '..');
const declared = require('../package.json').devDependencies['semantic-release'];
const locked = require('../package-lock.json').packages['node_modules/semantic-release'].version;
const installed = require('../node_modules/semantic-release/package.json');
assert.equal(locked, declared, 'Locked release tool version differs from the declared version');
assert.equal(installed.version, declared, 'Installed release tool version differs from the declared version');
const bin = typeof installed.bin === 'string' ? installed.bin : installed.bin['semantic-release'];
assert.ok(fs.statSync(path.join(root, 'node_modules', 'semantic-release', bin)).isFile(),
  'Installed semantic-release executable is missing');
console.log('semantic-release ' + installed.version);
