import assert from 'node:assert/strict';
import { createHash } from 'node:crypto';
import { mkdtempSync, mkdirSync, readFileSync, renameSync, rmSync, symlinkSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import test from 'node:test';
import { migrateCompilerAssembly } from '../migrate-compiler-assembly.mjs';

const base = '77835086a216aee22fc42c6aeab0061db7cccb5e';
const proposed = readFileSync(new URL('./fixtures/prepartition-verifier.txt', import.meta.url), 'utf8');
const line = '    <AssemblyName>T</AssemblyName>\n';
assert.equal(proposed.split(line).length, 2);
const original = proposed.replace(line, '');
const fixtureProposed = readFileSync(new URL('./fixtures/prepartition-output-test.txt', import.meta.url), 'utf8');
const start = fixtureProposed.indexOf('// Project away the later assembly-name-only migration');
const end = fixtureProposed.indexOf('const start = proposed.indexOf(', start);
assert(start >= 0 && end > start);
const oldLine = "const proposed = readFileSync(new URL('../verify-compiler.mjs', import.meta.url), 'utf8');\n";
const fixtureOriginal = fixtureProposed.slice(0, start) + oldLine + fixtureProposed.slice(end);
const paths = ['.github/ai/verify-compiler.mjs', '.github/ai/tests/compiler-output-migration.test.mjs'];
const originals = [original, fixtureOriginal], proposedFiles = [proposed, fixtureProposed];

function fixture() {
  const root = mkdtempSync(join(tmpdir(), 'dsharp-assembly-migration-'));
  const trusted = join(root, 'trusted'), candidate = join(root, 'candidate');
  for (const path of [trusted, candidate]) mkdirSync(join(path, '.github/ai/tests'), { recursive: true });
  for (let i = 0; i < paths.length; i++) {
    writeFileSync(join(trusted, paths[i]), originals[i]);
    writeFileSync(join(candidate, paths[i]), proposedFiles[i]);
  }
  writeFileSync(join(trusted, 'untouched'), 'trusted evidence');
  return { root, trusted, candidate };
}

test('assembly migration changes only the exact trusted verifier and fixture on the reviewed base', () => {
  const f = fixture();
  try {
    assert.equal(migrateCompilerAssembly(f.trusted, f.candidate, '0'.repeat(40)), false);
    for (let i = 0; i < paths.length; i++) assert.equal(readFileSync(join(f.trusted, paths[i]), 'utf8'), originals[i]);
    assert.equal(migrateCompilerAssembly(f.trusted, f.candidate, base), true);
    for (let i = 0; i < paths.length; i++) {
      assert.equal(readFileSync(join(f.trusted, paths[i]), 'utf8'), proposedFiles[i]);
      assert.equal(readFileSync(join(f.candidate, paths[i]), 'utf8'), proposedFiles[i]);
    }
    assert.equal(readFileSync(join(f.trusted, 'untouched'), 'utf8'), 'trusted evidence');
    assert.throws(() => migrateCompilerAssembly(f.trusted, f.candidate, base), /Unexpected trusted/);
  } finally { rmSync(f.root, { recursive: true, force: true }); }
});

test('assembly migration rejects altered verifier or fixture without partial writes', () => {
  for (const side of ['trusted', 'candidate']) for (const relative of paths) {
    const f = fixture();
    try {
      const path = join(f[side], relative);
      writeFileSync(path, readFileSync(path, 'utf8') + '\n// unexpected\n');
      const before = paths.map(path => readFileSync(join(f.trusted, path), 'utf8'));
      assert.throws(() => migrateCompilerAssembly(f.trusted, f.candidate, base), /Unexpected/);
      assert.deepEqual(paths.map(path => readFileSync(join(f.trusted, path), 'utf8')), before);
    } finally { rmSync(f.root, { recursive: true, force: true }); }
  }
});

test('assembly migration rejects symlinked verifier files and parents', () => {
  for (const side of ['trusted', 'candidate']) for (const component of [...paths, '.github/ai', '.github/ai/tests']) {
    const f = fixture();
    try {
      const target = join(f[side], component), moved = target + '.saved';
      renameSync(target, moved);
      symlinkSync(moved, target, paths.includes(component) ? 'file' : 'dir');
      assert.throws(() => migrateCompilerAssembly(f.trusted, f.candidate, base), /Unsafe verifier/);
    } finally { rmSync(f.root, { recursive: true, force: true }); }
  }
});

test('CI pins the exact migration code and reviewed base', () => {
  const migration = readFileSync(new URL('../migrate-compiler-assembly.mjs', import.meta.url));
  const digest = createHash('sha256').update(migration).digest('hex');
  const workflow = readFileSync(new URL('../../workflows/ci.yml', import.meta.url), 'utf8');
  assert(workflow.includes(digest + '  candidate/.github/ai/migrate-compiler-assembly.mjs'));
  assert(workflow.includes('"' + base + '"'));
  assert(workflow.includes('git -C trusted rev-parse HEAD'));
});
