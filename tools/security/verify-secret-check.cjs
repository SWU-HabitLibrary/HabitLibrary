'use strict';
const assert = require('node:assert/strict');
const { scanText, protectedPath } = require('./check-secrets.cjs');
const fs = require('node:fs');
const path = require('node:path');
const cp = require('node:child_process');
assert.ok(scanText('apiKey = "' + 'aB93'.repeat(8) + '"').some(x => x.rule === 'literal-secret'));
assert.ok(scanText('sk-' + 'abcDEF123'.repeat(5)).some(x => x.rule === 'provider-key'));
assert.ok(scanText('-----BEGIN ' + 'PRIVATE KEY-----').some(x => x.rule === 'private-key'));
assert.equal(scanText('const apiKey = process.env.API_KEY;').length, 0);
assert.equal(scanText('apiKey = "YOUR_API_KEY_PLACEHOLDER"').length, 0);
for (const file of ['.env', 'sub/.env.local', 'Signing/AuthKey.p8', 'Assets/Saves/Character.json', 'tools/development-dashboard/dist/data.js', 'docs/PRIVATE.md', 'deliverables/report.html']) assert.ok(protectedPath(file), file);
for (const file of ['.env.example', 'Assets/Scripts/System/GameManager.cs', 'tools/security/check-secrets.cjs']) assert.equal(protectedPath(file), false, file);
const fixtureRoot = path.resolve(__dirname, '../../Logs/SecretCheckFixture-' + require('node:crypto').randomUUID());
fs.mkdirSync(path.join(fixtureRoot, 'tools/security'), { recursive: true });
fs.copyFileSync(path.join(__dirname, 'check-secrets.cjs'), path.join(fixtureRoot, 'tools/security/check-secrets.cjs'));
function fixtureGit(args) {
  const result = cp.spawnSync('git', ['-c', 'safe.directory=' + fixtureRoot.replace(/\\/g, '/'), ...args], { cwd: fixtureRoot, encoding: 'utf8' });
  assert.equal(result.status, 0, 'Fixture Git command failed (content withheld).');
}
fixtureGit(['init', '--quiet']);
const synthetic = 'sk-' + 'abcDEF123'.repeat(5);
fs.writeFileSync(path.join(fixtureRoot, 'example.cs'), 'var value = "' + synthetic + '";');
fs.writeFileSync(path.join(fixtureRoot, '.env'), 'PLACEHOLDER_ONLY=1');
fixtureGit(['add', 'example.cs', '.env']);
// Changing the working copy must not hide a secret that is still in the Git index.
fs.writeFileSync(path.join(fixtureRoot, 'example.cs'), '// clean working copy');
const staged = cp.spawnSync(process.execPath, [path.join(fixtureRoot, 'tools/security/check-secrets.cjs'), '--staged'], { cwd: fixtureRoot, encoding: 'utf8' });
assert.equal(staged.status, 1);
const report = JSON.parse(staged.stdout);
assert.ok(report.findings.some(item => item.file === 'example.cs' && item.rule === 'provider-key'));
assert.ok(report.blockedPaths.some(item => item.file === '.env'));
assert.ok(!staged.stdout.includes(synthetic), 'Credential values must never appear in reports.');
console.log('PASS: patterns, placeholders, protected paths and actual staged-vs-working-copy rejection; no values in output.');
