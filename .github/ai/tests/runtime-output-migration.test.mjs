import assert from 'node:assert/strict';
import { createHash } from 'node:crypto';
import { mkdtempSync, mkdirSync, readFileSync, renameSync, rmSync, symlinkSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import test from 'node:test';
import { migrateRuntimeOutput } from '../migrate-runtime-output.mjs';

const base = 'a54fad79136f2a19efcd4952bb77d4ed3d6aa803';
const relative = 'tests/DSharp.Runtime.Tests/DSharp.Runtime.Tests.csproj';
// Freeze this historical migration independently of future project changes.
const proposed = readFileSync(new URL('./fixtures/runtime-output-project.txt', import.meta.url), 'utf8');
const proposedPath = `<OutputPath Condition="'$(Configuration)' == 'Release'">../../r/</OutputPath>
    <OutputPath Condition="'$(Configuration)' != 'Release'">../../r/bin/$(Configuration)/</OutputPath>`;
const original = proposed.replace(proposedPath, '<OutputPath>../../r/bin/$(Configuration)/</OutputPath>');
assert.notEqual(original, proposed);

function fixture() {
  const root = mkdtempSync(join(tmpdir(), 'dsharp-runtime-output-'));
  const trusted = join(root, 'trusted'), candidate = join(root, 'candidate');
  for (const path of [trusted, candidate]) mkdirSync(join(path, 'tests/DSharp.Runtime.Tests'), { recursive: true });
  writeFileSync(join(trusted, relative), original);
  writeFileSync(join(candidate, relative), proposed);
  writeFileSync(join(trusted, 'untouched'), 'trusted evidence');
  return { root, trusted, candidate };
}

test('runtime output migration changes only the exact reviewed base and project', () => {
  const f = fixture();
  try {
    assert.equal(migrateRuntimeOutput(f.trusted, f.candidate, '0'.repeat(40)), false);
    assert.equal(readFileSync(join(f.trusted, relative), 'utf8'), original);
    assert.equal(migrateRuntimeOutput(f.trusted, f.candidate, base), true);
    assert.equal(readFileSync(join(f.trusted, relative), 'utf8'), proposed);
    assert.equal(readFileSync(join(f.candidate, relative), 'utf8'), proposed);
    assert.equal(readFileSync(join(f.trusted, 'untouched'), 'utf8'), 'trusted evidence');
    assert.throws(() => migrateRuntimeOutput(f.trusted, f.candidate, base), /Unexpected trusted/);
  } finally { rmSync(f.root, { recursive: true, force: true }); }
});

test('runtime output migration fails closed on unexpected bytes and symlinks', () => {
  for (const side of ['trusted', 'candidate']) {
    for (const problem of ['bytes', 'file', 'directory']) {
      const f = fixture();
      try {
        const path = join(f[side], relative);
        if (problem === 'bytes') writeFileSync(path, readFileSync(path, 'utf8') + '\n<!-- unexpected -->\n');
        else {
          const target = problem === 'file' ? path : join(f[side], 'tests/DSharp.Runtime.Tests');
          renameSync(target, target + '.saved');
          symlinkSync(target + '.saved', target, problem === 'file' ? 'file' : 'dir');
        }
        const before = readFileSync(join(f.trusted, relative), 'utf8');
        assert.throws(() => migrateRuntimeOutput(f.trusted, f.candidate, base), /Unexpected|Unsafe runtime/);
        assert.equal(readFileSync(join(f.trusted, relative), 'utf8'), before);
      } finally { rmSync(f.root, { recursive: true, force: true }); }
    }
  }
});

test('CI pins the runtime migration code and reviewed base', () => {
  const migration = readFileSync(new URL('../migrate-runtime-output.mjs', import.meta.url));
  const digest = createHash('sha256').update(migration).digest('hex');
  const workflow = readFileSync(new URL('../../workflows/ci.yml', import.meta.url), 'utf8');
  assert(workflow.includes(digest + '  candidate/.github/ai/migrate-runtime-output.mjs'));
  assert(workflow.includes('"' + base + '"'));
  assert(workflow.includes('git -C trusted rev-parse HEAD'));
});
