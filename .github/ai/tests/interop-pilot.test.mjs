import assert from 'node:assert/strict';
import { test } from 'node:test';
import { requirePilotFailure } from '../interop-pilot.mjs';

const namespace = 'http://microsoft.com/schemas/VisualStudio/TeamTest/2010';
const result = (testId, testName, outcome) => ({ attributes: { testId, testName, outcome } });
const named = result('pilot', 'InteropVerifierFailurePilot.DeliberateFailure', 'Failed');

function check(status, ...cases) {
  requirePilotFailure(status, { name: 'TestRun', namespace },
    (_report, nodeName, ns) => {
      assert.equal(nodeName, 'UnitTestResult');
      assert.equal(ns, namespace);
      return cases;
    });
}

test('requires an actual named failure alongside passing tests', () => {
  check(1, named, result('regular', 'FixtureSetupTests.Case', 'Passed'));
  assert.throws(() => check(0, named), /did not fail verification/);
  assert.throws(() => check(1, result('pilot', 'OtherTest', 'Failed')), /named interop failure/);
  assert.throws(() => check(1, named, result('second', 'OtherTest', 'NotExecuted')), /only the named intentional failure/);
  assert.throws(() => check(1, named, named), /Invalid interop results/);
});
