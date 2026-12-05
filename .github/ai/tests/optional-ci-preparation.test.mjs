import test from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync, mkdtempSync, mkdirSync, writeFileSync, symlinkSync, rmSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { spawnSync } from 'node:child_process';

const workflow = readFileSync(new URL('../../workflows/ci.yml', import.meta.url), 'utf8');
for (const [job, next, label] of [['sqlite-verification', 'http-verification', 'SQLite'], ['http-verification', 'postgres-business-verification', 'HTTP']]) {
  const block = workflow.split(`  ${job}:\n`)[1]?.split(`  ${next}:\n`)[0];
  assert.ok(block, `${job} exists`);
  const match = block.match(new RegExp(`      - name: Prepare ${label} verifier dependencies\\n        run: \\|\\n([\\s\\S]*?)(?=      - name:)`));
  assert.ok(match, `${job} preparation exists`);
  const script = match[1].split('\n').map(line => line.replace(/^          /, '')).join('\n');

  test(`${label} preserves trusted preparation and verification order`, () => {
    assert.equal((block.match(/global-json-file: trusted\/global.json/g) ?? []).length, 1);
    assert.doesNotMatch(block, /global-json-file: candidate\/global.json|bash candidate\/\.github\/ai\/bootstrap\.sh/);
    assert.ok(block.indexOf(`Prepare ${label} verifier dependencies`) < block.indexOf(`Verify ${label} candidate with the base harness`));
    assert.ok(block.includes(`Verify ${label} with the proposed harness`));
    assert.ok(block.includes(`Prove ${label} verifier rejects a failing feature`));
    assert.match(script, /npm ci --prefix candidate --ignore-scripts --no-audit --no-fund/);
  });

  for (const scenario of ['matching', 'different-sdk', 'missing-lock', 'symlink-lock', 'npm-config', 'shrinkwrap', 'modules', 'unsafe-parent', 'missing-bootstrap']) {
    test(`${label} preparation: ${scenario}`, () => {
      const root = mkdtempSync(join(tmpdir(), 'dsharp-prep-'));
      try {
        for (const dir of ['trusted/.github/ai', 'candidate/.github/ai', 'bin']) mkdirSync(join(root, dir), { recursive: true });
        for (const tree of ['trusted', 'candidate']) for (const f of ['global.json', 'package.json', 'package-lock.json']) writeFileSync(join(root, tree, f), `matching ${f}\n`);
        writeFileSync(join(root, 'trusted/.github/ai/bootstrap.sh'), '#!/bin/bash\nexit 0\n');
        writeFileSync(join(root, 'bin/npm'), '#!/bin/bash\n[[ "$*" == "ci --prefix candidate --ignore-scripts --no-audit --no-fund" ]]\n', { mode: 0o755 });
        if (scenario === 'different-sdk') writeFileSync(join(root, 'candidate/global.json'), 'different\n');
        if (scenario === 'missing-lock') rmSync(join(root, 'candidate/package-lock.json'));
        if (scenario === 'symlink-lock') { rmSync(join(root, 'candidate/package-lock.json')); symlinkSync('../trusted/package-lock.json', join(root, 'candidate/package-lock.json')); }
        if (scenario === 'npm-config') writeFileSync(join(root, 'candidate/.npmrc'), '');
        if (scenario === 'shrinkwrap') writeFileSync(join(root, 'candidate/npm-shrinkwrap.json'), '{}');
        if (scenario === 'modules') mkdirSync(join(root, 'candidate/node_modules'));
        if (scenario === 'unsafe-parent') { rmSync(join(root, 'candidate/.github'), { recursive: true }); symlinkSync('../trusted/.github', join(root, 'candidate/.github')); }
        if (scenario === 'missing-bootstrap') rmSync(join(root, 'trusted/.github/ai/bootstrap.sh'));
        const result = spawnSync('bash', ['-c', script], { cwd: root, env: { ...process.env, PATH: `${join(root, 'bin')}:${process.env.PATH}` }, encoding: 'utf8' });
        assert.equal(result.status === 0, scenario === 'matching', `${scenario}: ${result.stdout} ${result.stderr}`);
      } finally { rmSync(root, { recursive: true, force: true }); }
    });
  }
}
