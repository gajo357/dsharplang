import assert from 'node:assert/strict';
import { createHash } from 'node:crypto';
import { mkdtempSync, mkdirSync, readFileSync, renameSync, rmSync, symlinkSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import test from 'node:test';
import { migrateCompilerOutput } from '../migrate-compiler-output.mjs';

const base = '616e47a1471f9c9a741eedc06122bd7058c41e9f';
// Project away the later assembly-name-only migration when testing this older
// output-path migration against its original, pinned verifier bytes.
const current = readFileSync(new URL('./fixtures/prepartition-verifier.txt', import.meta.url), 'utf8');
const assemblyLine = '    <AssemblyName>T</AssemblyName>\n';
assert.equal(current.split(assemblyLine).length, 2, 'Unexpected short-assembly insertion count');
const proposed = current.replace(assemblyLine, '');
const start = proposed.indexOf('  // Keep the same five-level test path used by the hosted Compiler workflow.');
const end = proposed.indexOf('  const features = files(', start);
assert(start >= 0 && end > start, 'Missing reviewed short-output insertion');
const projected = proposed.slice(0, start) + proposed.slice(end);
assert.equal(projected.split('export CustomBeforeMicrosoftCommonTargets=/w/test-output.targets\n').length, 2);
const original = projected.replace('export CustomBeforeMicrosoftCommonTargets=/w/test-output.targets\n', '');
const fixtureProposed = readFileSync(new URL('./fixtures/prepartition-mount-test.txt', import.meta.url), 'utf8');
const fixtureStart = fixtureProposed.indexOf('// Reconstruct the exact earlier /w-only verifier;');
const lastLine = "const original = proposed.replaceAll('/w', '/work');";
const fixtureEnd = fixtureProposed.indexOf(lastLine, fixtureStart) + lastLine.length;
assert(fixtureStart >= 0 && fixtureEnd >= fixtureStart + lastLine.length);
const fixtureOriginal = fixtureProposed.slice(0, fixtureStart) +
  "const proposed = readFileSync(new URL('../verify-compiler.mjs', import.meta.url), 'utf8');\n" + lastLine + fixtureProposed.slice(fixtureEnd);
const paths = ['.github/ai/verify-compiler.mjs', '.github/ai/tests/compiler-mount-migration.test.mjs'];
const originals = [original, fixtureOriginal], proposedFiles = [proposed, fixtureProposed];

function fixture() {
  const root = mkdtempSync(join(tmpdir(), 'dsharp-output-migration-'));
  const trusted = join(root, 'trusted'), candidate = join(root, 'candidate');
  for (const path of [trusted, candidate]) mkdirSync(join(path, '.github/ai/tests'), { recursive: true });
  for (let i = 0; i < paths.length; i++) {
    writeFileSync(join(trusted, paths[i]), originals[i]);
    writeFileSync(join(candidate, paths[i]), proposedFiles[i]);
  }
  writeFileSync(join(trusted, 'untouched'), 'trusted evidence');
  return { root, trusted, candidate };
}

test('compiler output migration changes only the two exact reviewed files', () => {
  const f = fixture();
  try {
    assert.equal(migrateCompilerOutput(f.trusted, f.candidate, '0'.repeat(40)), false);
    for (let i = 0; i < paths.length; i++) assert.equal(readFileSync(join(f.trusted, paths[i]), 'utf8'), originals[i]);
    assert.equal(migrateCompilerOutput(f.trusted, f.candidate, base), true);
    for (let i = 0; i < paths.length; i++) {
      assert.equal(readFileSync(join(f.trusted, paths[i]), 'utf8'), proposedFiles[i]);
      assert.equal(readFileSync(join(f.candidate, paths[i]), 'utf8'), proposedFiles[i]);
    }
    assert.equal(readFileSync(join(f.trusted, 'untouched'), 'utf8'), 'trusted evidence');
    assert.throws(() => migrateCompilerOutput(f.trusted, f.candidate, base), /Unexpected trusted/);
  } finally { rmSync(f.root, { recursive: true, force: true }); }
});

test('compiler output migration rejects altered verifier or fixture without partial writes', () => {
  for (const side of ['trusted', 'candidate']) for (const relative of paths) {
    const f = fixture();
    try {
      const path = join(f[side], relative);
      writeFileSync(path, readFileSync(path, 'utf8') + '\n// unexpected\n');
      const before = paths.map(item => readFileSync(join(f.trusted, item), 'utf8'));
      assert.throws(() => migrateCompilerOutput(f.trusted, f.candidate, base), /Unexpected/);
      assert.deepEqual(paths.map(item => readFileSync(join(f.trusted, item), 'utf8')), before);
    } finally { rmSync(f.root, { recursive: true, force: true }); }
  }
});

test('compiler output migration rejects symlinked verifier files and parents', () => {
  for (const side of ['trusted', 'candidate']) for (const component of [...paths, '.github/ai', '.github/ai/tests']) {
    const f = fixture();
    try {
      const target = join(f[side], component), moved = target + '.saved';
      renameSync(target, moved);
      symlinkSync(moved, target, paths.includes(component) ? 'file' : 'dir');
      assert.throws(() => migrateCompilerOutput(f.trusted, f.candidate, base), /Unsafe verifier/);
    } finally { rmSync(f.root, { recursive: true, force: true }); }
  }
});

test('CI pins the exact migration code and reviewed base', () => {
  const migration = readFileSync(new URL('../migrate-compiler-output.mjs', import.meta.url));
  const digest = createHash('sha256').update(migration).digest('hex');
  const workflow = readFileSync(new URL('../../workflows/ci.yml', import.meta.url), 'utf8');
  assert(workflow.includes(digest + '  candidate/.github/ai/migrate-compiler-output.mjs'));
  assert(workflow.includes('"' + base + '"'));
  assert(workflow.includes('git -C trusted rev-parse HEAD'));
});
