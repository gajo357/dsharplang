import assert from 'node:assert/strict';
import { createHash } from 'node:crypto';
import { mkdtempSync, mkdirSync, readFileSync, renameSync, rmSync, symlinkSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import test from 'node:test';
import { migrateCompilerMount } from '../migrate-compiler-mount.mjs';

const base = '9dab04059a59c546d7985c641de1b931cab7b506';
// Reconstruct the exact earlier /w-only verifier; the following short-output
// migration is separate and must not change the earlier migration's evidence.
const current = readFileSync(new URL('./fixtures/prepartition-verifier.txt', import.meta.url), 'utf8');
const start = current.indexOf('  // Keep the same five-level test path used by the hosted Compiler workflow.');
const end = current.indexOf('  const features = files(', start);
assert(start >= 0 && end > start, 'Missing reviewed short-output insertion');
const projected = current.slice(0, start) + current.slice(end);
assert.equal(projected.split('export CustomBeforeMicrosoftCommonTargets=/w/test-output.targets\n').length, 2);
const proposed = projected.replace('export CustomBeforeMicrosoftCommonTargets=/w/test-output.targets\n', '');
const original = proposed.replaceAll('/w', '/work');
const relative = '.github/ai/verify-compiler.mjs';

function fixture() {
  const root = mkdtempSync(join(tmpdir(), 'dsharp-mount-migration-'));
  const trusted = join(root, 'trusted'), candidate = join(root, 'candidate');
  for (const path of [trusted, candidate]) mkdirSync(join(path, '.github/ai'), { recursive: true });
  writeFileSync(join(trusted, relative), original);
  writeFileSync(join(candidate, relative), proposed);
  writeFileSync(join(trusted, 'untouched'), 'trusted evidence');
  return { root, trusted, candidate };
}

test('compiler mount migration changes only the exact reviewed base and verifier', () => {
  const f = fixture();
  try {
    assert.equal(migrateCompilerMount(f.trusted, f.candidate, '0'.repeat(40)), false);
    assert.equal(readFileSync(join(f.trusted, relative), 'utf8'), original);
    assert.equal(migrateCompilerMount(f.trusted, f.candidate, base), true);
    assert.equal(readFileSync(join(f.trusted, relative), 'utf8'), proposed);
    assert.equal(readFileSync(join(f.candidate, relative), 'utf8'), proposed);
    assert.equal(readFileSync(join(f.trusted, 'untouched'), 'utf8'), 'trusted evidence');
    assert.throws(() => migrateCompilerMount(f.trusted, f.candidate, base), /Unexpected trusted/);
  } finally { rmSync(f.root, { recursive: true, force: true }); }
});

test('compiler mount migration rejects changed trusted or candidate verifier', () => {
  for (const side of ['trusted', 'candidate']) {
    const f = fixture();
    try {
      const path = join(f[side], relative);
      writeFileSync(path, readFileSync(path, 'utf8') + '\n// unexpected\n');
      const before = readFileSync(join(f.trusted, relative), 'utf8');
      assert.throws(() => migrateCompilerMount(f.trusted, f.candidate, base), /Unexpected/);
      assert.equal(readFileSync(join(f.trusted, relative), 'utf8'), before);
    } finally { rmSync(f.root, { recursive: true, force: true }); }
  }
});

test('compiler mount migration rejects symlinked verifier files and parents', () => {
  for (const side of ['trusted', 'candidate']) {
    for (const component of ['file', 'directory']) {
      const f = fixture();
      try {
        const target = component === 'file' ? join(f[side], relative) : join(f[side], '.github/ai');
        const moved = target + '.saved';
        renameSync(target, moved);
        symlinkSync(moved, target, component === 'file' ? 'file' : 'dir');
        assert.throws(() => migrateCompilerMount(f.trusted, f.candidate, base), /Unsafe verifier/);
      } finally { rmSync(f.root, { recursive: true, force: true }); }
    }
  }
});


test('CI pins the exact migration code and reviewed base', () => {
  const migration = readFileSync(new URL('../migrate-compiler-mount.mjs', import.meta.url));
  const digest = createHash('sha256').update(migration).digest('hex');
  const workflow = readFileSync(new URL('../../workflows/ci.yml', import.meta.url), 'utf8');
  assert(workflow.includes(digest + '  candidate/.github/ai/migrate-compiler-mount.mjs'));
  assert(workflow.includes('"' + base + '"'));
  assert(workflow.includes('git -C trusted rev-parse HEAD'));
});
