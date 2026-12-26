import assert from 'node:assert/strict';
import { cpSync, mkdirSync, mkdtempSync, readFileSync, rmSync, symlinkSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { dirname, join } from 'node:path';
import { test } from 'node:test';
import { fileURLToPath } from 'node:url';
import { stageInterop } from '../verify-interop.mjs';

const root = fileURLToPath(new URL('../../..', import.meta.url));
const feature = 'tests/interop-features/FixtureSetupTests.cs';
const input = 'tests/interop-fixtures/Consumer/packages.lock.json';

function scratch(operation) {
  const temp = mkdtempSync(join(tmpdir(), 'interop-stage-test-'));
  try {
    const paths = ['trusted', 'candidate', 'stage'].map(name => join(temp, name));
    for (const path of paths) mkdirSync(path);
    for (const destination of paths.slice(0, 2)) {
      for (const path of ['global.json', 'Directory.Build.props', 'NuGet.Config', '.github/ai/compiler-image.txt',
        'tests/interop-fixtures', 'tests/DSharp.Interop.Tests', 'tests/interop-features']) {
        mkdirSync(dirname(join(destination, path)), { recursive: true });
        cpSync(join(root, path), join(destination, path), { recursive: true,
          filter: source => !['bin', 'obj'].includes(source.split('/').at(-1)) });
      }
    }
    operation(...paths);
  } finally {
    rmSync(temp, { recursive: true, force: true });
  }
}

test('copies only the fixed trusted inputs and additive feature C#', () => scratch((trusted, candidate, stage) => {
  writeFileSync(join(candidate, 'Directory.Build.targets'), 'ordinary unused scratch');
  writeFileSync(join(candidate, 'tests/interop-features/NewFeature.cs'), 'public sealed class NewFeature {}');
  stageInterop(trusted, candidate, stage);
  assert.equal(readFileSync(join(stage, 'tests/interop-features/NewFeature.cs'), 'utf8'), 'public sealed class NewFeature {}');
  assert.deepEqual(readFileSync(join(trusted, feature)), readFileSync(join(stage, feature)));
  assert.throws(() => readFileSync(join(stage, 'Directory.Build.targets')), { code: 'ENOENT' });
}));

test('rejects changes to the locked consumer before it can run', () => scratch((trusted, candidate, stage) => {
  writeFileSync(join(candidate, input), '{}');
  assert.throws(() => stageInterop(trusted, candidate, stage), /Changed trusted input/);
}));

test('rejects missing trusted inputs, deleted tests and symbolic additions', () => scratch((trusted, candidate, stage) => {
  rmSync(join(candidate, feature));
  assert.throws(() => stageInterop(trusted, candidate, stage), /Deleted trusted interop feature/);
  cpSync(join(trusted, feature), join(candidate, feature));
  symlinkSync('FixtureSetupTests.cs', join(candidate, 'tests/interop-features/Alias.cs'));
  assert.throws(() => stageInterop(trusted, candidate, stage), /Unexpected feature input/);
  rmSync(join(trusted, input));
  assert.throws(() => stageInterop(trusted, candidate, stage), { code: 'ENOENT' });
}));
