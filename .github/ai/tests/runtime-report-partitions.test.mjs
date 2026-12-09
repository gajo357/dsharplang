import assert from 'node:assert/strict';
import { mkdtempSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import test from 'node:test';
import { runtimeFeatureResults, runtimeJsonClassPrefix } from '../verify-runtime.mjs';

function fixture(t) {
  const directory = mkdtempSync(join(tmpdir(), 'runtime-report-partitions-'));
  t.after(() => rmSync(directory, { recursive: true, force: true }));
  const json = join(directory, 'json.trx');
  const other = join(directory, 'other.trx');
  function report(path, id, className, outcome = 'Passed') {
    const passed = outcome === 'Passed' ? 1 : 0;
    writeFileSync(path, `<TestRun xmlns="http://microsoft.com/schemas/VisualStudio/TeamTest/2010">
      <Results><UnitTestResult testId="${id}" outcome="${outcome}"/></Results>
      <TestDefinitions><UnitTest id="${id}"><TestMethod className="${className}" name="Case"/></UnitTest></TestDefinitions>
      <ResultSummary outcome="Completed"><Counters total="1" executed="1" passed="${passed}"/></ResultSummary>
    </TestRun>`);
  }
  report(json, 'json-id', `${runtimeJsonClassPrefix}CodecTests`);
  report(other, 'other-id', 'DSharp.Runtime.Tests.Features.VolatileStoreTests');
  return { json, other, report };
}

test('runtime feature partitions retain all previously discovered identities', t => {
  const { json, other } = fixture(t);
  assert.deepEqual(runtimeFeatureResults(json, other, ['other-id', 'json-id']),
    { total: 2, passed: 2, skipped: 0, partitions: 2, ids: ['json-id', 'other-id'] });
  assert.throws(() => runtimeFeatureResults(json, other, ['missing-id']), /Prior runtime feature result missing/);
});

test('runtime feature partitions reject misplaced or duplicate identities', t => {
  const { json, other, report } = fixture(t);
  assert.throws(() => runtimeFeatureResults(other, json), /wrong partition/);
  report(other, 'json-id', 'DSharp.Runtime.Tests.Features.VolatileStoreTests');
  assert.throws(() => runtimeFeatureResults(json, other), /Duplicate runtime feature result/);
});

test('each runtime feature report must independently pass existing evidence checks', t => {
  const { json, other, report } = fixture(t);
  report(other, 'other-id', 'DSharp.Runtime.Tests.Features.VolatileStoreTests', 'Failed');
  assert.throws(() => runtimeFeatureResults(json, other), /Failed or skipped tests/);
  writeFileSync(other, ' '.repeat(512001));
  assert.throws(() => runtimeFeatureResults(json, other), /Oversized report/);
});
