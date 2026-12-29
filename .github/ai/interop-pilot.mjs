import assert from 'node:assert/strict';
import { spawnSync } from 'node:child_process';
import { lstatSync, mkdirSync, mkdtempSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';
import { stageInterop, validationFrom } from './verify-interop.mjs';

const testClass = 'InteropVerifierFailurePilot';
const testName = `${testClass}.DeliberateFailure`;
const namespace = 'http://microsoft.com/schemas/VisualStudio/TeamTest/2010';

export function requirePilotFailure(status, report, descendants) {
  assert(Number.isInteger(status) && status !== 0, 'Intentional interop failure did not fail verification');
  assert(report.name === 'TestRun' && report.namespace === namespace, 'Expected interop VSTest report');
  const cases = descendants(report, 'UnitTestResult', namespace);
  const ids = cases.map(result => result.attributes.testId);
  assert(cases.length > 0 && ids.every(Boolean) && new Set(ids).size === cases.length, 'Invalid interop results');
  const failures = cases.filter(result => result.attributes.outcome !== 'Passed');
  assert.equal(failures.length, 1, 'Expected only the named intentional failure');
  assert.equal(failures[0].attributes.outcome, 'Failed');
  assert.equal(failures[0].attributes.testName, testName, 'The named interop failure was not observed');
}

async function pilot(trusted, candidate, reports, cache) {
  const { compilerResults, descendants, readXml } = await validationFrom(trusted);
  const root = mkdtempSync(join(tmpdir(), 'dsharp-interop-pilot-'));
  try {
    stageInterop(trusted, candidate, root);
    const probe = join(root, 'tests/interop-features', `${testClass}.cs`);
    writeFileSync(probe, 'using Xunit;\npublic sealed class InteropVerifierFailurePilot { [Fact] public void DeliberateFailure() => Assert.Fail("intentional interop verifier pilot"); }\n', { flag: 'wx' });
    mkdirSync(reports, { recursive: true });
    const trial = mkdtempSync(join(reports, 'failure-'));
    const clean = mkdtempSync(join(reports, 'clean-'));
    const verifier = join(trusted, '.github/ai/verify-interop.mjs');

    function run(destination) {
      const result = spawnSync(process.execPath, [verifier, trusted, root, destination, cache],
        { stdio: 'inherit', timeout: 660000, killSignal: 'SIGKILL' });
      if (result.error) throw result.error;
      return result.status;
    }
    const status = run(trial);
    const baseline = compilerResults(join(trial, 'interop-baseline.trx'));
    const failureReport = join(trial, 'interop-features.trx');
    assert(lstatSync(failureReport).isFile(), 'Missing feature report after intentional failure');
    requirePilotFailure(status, readXml(failureReport), descendants);
    rmSync(probe);
    assert.equal(run(clean), 0, 'Interop verification failed after removing the intentional failure');
    const cleanFeatures = compilerResults(join(clean, 'interop-features.trx'));
    writeFileSync(join(clean, 'pilot.json'), JSON.stringify({ baseline, intentionalTest: testName,
      outcome: 'Failed', cleanFeatures }, null, 2));
    console.log('The offline interop verifier rejected the intentional feature failure and passed the clean rerun.');
  } finally {
    rmSync(root, { recursive: true, force: true });
  }
}

if (process.argv[1] && resolve(process.argv[1]) === fileURLToPath(import.meta.url)) {
  assert.equal(process.argv.length, 6, 'Usage: interop-pilot.mjs <trusted> <candidate> <reports> <cache>');
  await pilot(...process.argv.slice(2).map(value => resolve(value)));
}
