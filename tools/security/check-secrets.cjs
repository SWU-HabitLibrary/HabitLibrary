#!/usr/bin/env node
'use strict';
// Outputs locations and rule names only, never matched credentials or source lines.
const fs = require('node:fs');
const path = require('node:path');
const cp = require('node:child_process');
const root = path.resolve(__dirname, '../..');
const maxBytes = 4 * 1024 * 1024;
const rules = [
  ['private-key', /-----BEGIN (?:RSA |EC |OPENSSH |DSA |ENCRYPTED )?PRIVATE KEY-----/g],
  ['provider-key', /\b(?:sk-(?:proj-|svcacct-)?[A-Za-z0-9_-]{32,}|gh[pousr]_[A-Za-z0-9]{30,}|github_pat_[A-Za-z0-9_]{40,}|AIza[0-9A-Za-z_-]{35}|AKIA[0-9A-Z]{16}|xox[baprs]-[0-9A-Za-z-]{20,})\b/g],
  ['credential-in-url', /https?:\/\/[^\s/:'"]+:[^\s/@'"]+@[^\s/'"]+/g],
  ['literal-secret', /["']?(?:api[_-]?key|client[_-]?secret|access[_-]?token|auth[_-]?token|password|private[_-]?key)["']?\s*[:=]\s*["']([A-Za-z0-9_+/.=-]{16,})["']/gi]
];
function protectedPath(file) {
  const name = file.replace(/\\/g, '/');
  const base = path.posix.basename(name);
  if (/^\.env(?:\.|$)/i.test(base) && !/\.example$/i.test(base)) return true;
  if (/\.(pem|key|p8|p12|pfx|keystore|jks|mobileprovision)$/i.test(base)) return true;
  return /(^|\/)(?:\.secrets|\.credentials|\.aws|\.ssh|\.codex)(\/|$)/i.test(name) || /^(?:Assets\/Saves(?:\/|\.meta$)|tools\/development-dashboard\/|deliverables\/|Logs\/|UserSettings\/)/i.test(name) || /^docs\//i.test(name) || /^(?:credentials|service-account[^/]*)\.json$/i.test(base) || /^\.(?:netrc|pypirc)$/i.test(base);
}
function scanText(text) {
  const result = [];
  for (const [rule, pattern] of rules) {
    pattern.lastIndex = 0;
    for (const match of text.matchAll(pattern)) {
      const value = match[1] || match[0];
      if (rule === 'literal-secret' && /^(?:your[_-]|example|placeholder|replace[_-]|changeme|process\.|environment\.|[xX]+$|\$\{)/i.test(value)) continue;
      result.push({ rule, line: text.slice(0, match.index).split('\n').length });
    }
  }
  return result;
}
function git(args, input, binary = false) {
  const result = cp.spawnSync('git', ['-c', 'safe.directory=' + root.replace(/\\/g, '/'), ...args], { cwd: root, input, encoding: binary ? null : 'utf8', maxBuffer: 128 * 1024 * 1024 });
  if (result.status !== 0) throw new Error('Git inspection failed (' + args[0] + '). No content was printed.');
  return result.stdout;
}
function inspectBuffer(buffer, file, findings) {
  if (buffer.length > maxBytes || buffer.includes(0)) return false;
  for (const finding of scanText(buffer.toString('utf8'))) findings.push({ file, ...finding });
  return true;
}
function historyFiles() {
  const records = git(['rev-list', '--objects', '--all']).trim().split('\n');
  return records.flatMap(line => {
    const split = line.indexOf(' ');
    if (split < 0) return [];
    const oid = line.slice(0, split), file = line.slice(split + 1);
    return /(?:\.(?:cs|json|json5|md|txt|js|cjs|mjs|ts|tsx|html|css|yml|yaml|toml|ini|config|xml|plist|unity|prefab|asset|sh|ps1|pem|key|p8)|(?:^|\/)\.env[^/]*|(?:^|\/)(?:id_rsa|id_ed25519))$/i.test(file) ? [{ oid, file }] : [];
  });
}
function run(mode) {
  const findings = [], blocked = [];
  let checked = 0, skipped = 0;
  if (mode === '--private-board') {
    const walk = directory => {
      for (const item of fs.readdirSync(directory, { withFileTypes: true })) {
        if (item.name === '.git' || item.name === 'node_modules' || item.name.startsWith('.sites-')) continue;
        const full = path.join(directory, item.name);
        if (item.isDirectory()) walk(full);
        else if (item.isFile() && fs.statSync(full).size <= maxBytes) {
          if (inspectBuffer(fs.readFileSync(full), path.relative(root, full), findings)) checked++; else skipped++;
        } else skipped++;
      }
    };
    walk(path.join(root, 'tools/development-dashboard'));
  } else if (mode === '--history') {
    const entries = historyFiles();
    // Ask sizes first so a large binary or unexpected object cannot exhaust the buffer.
    const metadata = git(['cat-file', '--batch-check=%(objectname) %(objecttype) %(objectsize)'], entries.map(e => e.oid).join('\n') + '\n').trim().split('\n');
    const eligible = entries.filter((entry, index) => {
      const fields = (metadata[index] || '').split(' ');
      return fields[1] === 'blob' && Number(fields[2]) <= maxBytes;
    });
    for (let start = 0; start < eligible.length; start += 16) {
      const batch = eligible.slice(start, start + 16);
      const output = git(['cat-file', '--batch'], batch.map(e => e.oid).join('\n') + '\n', true);
      let offset = 0;
      for (const entry of batch) {
        const end = output.indexOf(10, offset);
        const size = Number(output.subarray(offset, end).toString().split(' ')[2]);
        const body = output.subarray(end + 1, end + 1 + size);
        if (inspectBuffer(body, entry.file + '@' + entry.oid.slice(0, 10), findings)) checked++; else skipped++;
        offset = end + 2 + size;
      }
    }
    skipped += entries.length - eligible.length;
  } else {
    const args = mode === '--staged' ? ['diff', '--cached', '--name-only', '--diff-filter=ACMR', '-z'] : mode === '--tracked' ? ['ls-files', '-z'] : ['ls-files', '-c', '-o', '--exclude-standard', '-z'];
    const files = [...new Set(git(args).split('\0').filter(Boolean))];
    for (const file of files) {
      if (protectedPath(file)) blocked.push({ file, rule: 'private-path' });
      let buffer;
      if (mode === '--staged') buffer = git(['show', ':' + file], undefined, true);
      else {
        const full = path.resolve(root, file);
        if (!full.startsWith(root + path.sep) || !fs.existsSync(full)) continue;
        if (!fs.lstatSync(full).isFile() || fs.statSync(full).size > maxBytes) { skipped++; continue; }
        buffer = fs.readFileSync(full);
      }
      if (inspectBuffer(buffer, file, findings)) checked++; else skipped++;
    }
  }
  return { mode, checkedTextFiles: checked, skippedBinaryOrLarge: skipped, findings, blockedPaths: blocked };
}
if (require.main === module) {
  try {
    const mode = process.argv[2] || '--worktree';
    if (!['--staged', '--tracked', '--worktree', '--history', '--private-board'].includes(mode)) throw new Error('Use --staged, --tracked, --worktree, --history or --private-board.');
    const report = run(mode);
    console.log(JSON.stringify(report, null, 2));
    if (report.findings.length || report.blockedPaths.length) process.exitCode = 1;
  } catch (error) { console.error(error.message); process.exitCode = 2; }
}
module.exports = { scanText, protectedPath, run };
