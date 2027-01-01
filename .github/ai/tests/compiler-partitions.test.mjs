import assert from 'node:assert/strict';
import { spawnSync } from 'node:child_process';
import { mkdtempSync, rmSync, symlinkSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { fileURLToPath } from 'node:url';
import test from 'node:test';

const checker = fileURLToPath(new URL('../../../scripts/check-test-partitions.mjs', import.meta.url));
const xml = (id, name, outcome = 'Passed') => `<?xml version="1.0"?>
<TestRun xmlns="http://microsoft.com/schemas/VisualStudio/TeamTest/2010">
<Results><UnitTestResult testId="${id}" testName="custom display name" outcome="${outcome}" /></Results>
<TestDefinitions><UnitTest id="${id}"><TestMethod className="${name}" name="Valid" /></UnitTest></TestDefinitions>
<ResultSummary outcome="Completed"><Counters total="1" executed="1" passed="1" /></ResultSummary>
</TestRun>`;
const actor = xml('a', 'DSharp.Tests.ActorSample.Valid');
const other = xml('b', 'DSharp.Tests.OtherSample.Valid');

test('compiler feature partitions require both disjoint, passing reports', () => {
  const directory = mkdtempSync(join(tmpdir(), 'dsharp-compiler-partitions-'));
  const a = join(directory, 'actor.trx'), b = join(directory, 'other.trx');
  const env = { ...process.env }; delete env.NODE_TEST_CONTEXT;
  const check = () => {
    const result = spawnSync(process.execPath, [checker, a, b], { encoding: 'utf8', env });
    if (result.error) throw result.error;
    return result;
  };
  try {
    writeFileSync(a, actor); writeFileSync(b, other);
    const valid = check();
    assert.equal(valid.status, 0, valid.stderr);
    assert.deepEqual(JSON.parse(valid.stdout), { suite: 'compiler', total: 2, passed: 2, skipped: 0, partitions: 2 });
    for (const bad of [
      xml('b', 'DSharp.Tests.OtherSample.Valid', 'Failed'),
      xml('b', 'DSharp.Tests.OtherSample.Valid', 'NotExecuted'),
      xml('a', 'DSharp.Tests.OtherSample.Valid'),
      xml('b', 'DSharp.Tests.ActorOther.Valid'),
      xml('b', ''),
      other.replace('<TestMethod ', '<MissingMethod '),
      other.replace('name="Valid"', 'name=""'),
      '<TestRun xmlns="http://microsoft.com/schemas/VisualStudio/TeamTest/2010"/>',
      'x'.repeat(512001)
    ]) {
      writeFileSync(b, bad);
      assert.notEqual(check().status, 0, 'invalid second partition must fail');
    }
    rmSync(b); assert.notEqual(check().status, 0, 'missing partition must fail');
    symlinkSync(a, b); assert.notEqual(check().status, 0, 'symlinked partition must fail');
    rmSync(b); writeFileSync(b, other);
    writeFileSync(a, xml('a', 'DSharp.Tests.ActorSample.Valid', 'Failed'));
    assert.notEqual(check().status, 0, 'failing first partition must fail');
  } finally { rmSync(directory, { recursive: true, force: true }); }
});

test('standalone compiler reports move M classes without changing the isolated partition', () => {
  const directory = mkdtempSync(join(tmpdir(), 'dsharp-standalone-partitions-'));
  const first = join(directory, 'first.trx'), second = join(directory, 'second.trx');
  const env = { ...process.env }; delete env.NODE_TEST_CONTEXT;
  const check = (...mode) => spawnSync(process.execPath, [checker, first, second, ...mode], { encoding: 'utf8', env });
  try {
    writeFileSync(first, xml('l', 'DSharp.Tests.LetSample'));
    writeFileSync(second, xml('m', 'DSharp.Tests.MatchSample'));
    const standalone = check('--standalone');
    assert.equal(standalone.status, 0, standalone.stderr);
    assert.deepEqual(JSON.parse(standalone.stdout), { suite: 'compiler', total: 2, passed: 2, skipped: 0, partitions: 2 });
    assert.match(check().stderr, /wrong partition/);
    assert.match(check('--unknown').stderr, /Unexpected compiler partition mode/);
    writeFileSync(first, xml('m', 'DSharp.Tests.MatchSample'));
    writeFileSync(second, xml('n', 'DSharp.Tests.NextSample'));
    assert.equal(check().status, 0);
    assert.match(check('--standalone').stderr, /wrong partition/);
    writeFileSync(first, xml('l', 'DSharp.Tests.LetSample'));
    writeFileSync(second, 'x'.repeat(512001));
    assert.match(check('--standalone').stderr, /Oversized report/);
  } finally { rmSync(directory, { recursive: true, force: true }); }
});
