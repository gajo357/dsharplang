import assert from 'node:assert/strict';
import { cpSync, mkdirSync, mkdtempSync, readFileSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { dirname, join } from 'node:path';
import { test } from 'node:test';
import { fileURLToPath } from 'node:url';
import { bootstrapInterop } from '../verify-interop.mjs';

const candidate = fileURLToPath(new URL('../../..', import.meta.url));
const reviewedBase = '084e9a15647e28d9deb86e1790bbdd4816fe7471';
const consumer = 'tests/interop-fixtures/Consumer/Consumer.csproj';

test('seeds only the exact initial base using the pinned files', () => {
  const trusted = mkdtempSync(join(tmpdir(), 'interop-bootstrap-test-'));
  try {
    assert.throws(() => bootstrapInterop(trusted, candidate, 'f'.repeat(40)), /unapproved base/);
    bootstrapInterop(trusted, candidate, reviewedBase);
    assert.deepEqual(readFileSync(join(trusted, consumer)), readFileSync(join(candidate, consumer)));
    assert.throws(() => bootstrapInterop(trusted, candidate, reviewedBase), /cannot replace a trusted file/);
  } finally {
    rmSync(trusted, { recursive: true, force: true });
  }
});

test('fails before copying inputs when a proposed trusted file has changed', () => {
  const root = mkdtempSync(join(tmpdir(), 'interop-bootstrap-change-'));
  try {
    const trusted = join(root, 'trusted');
    const proposed = join(root, 'candidate');
    mkdirSync(trusted);
    for (const path of ['tests/interop-fixtures', 'tests/DSharp.Interop.Tests', '.github/ai/interop-pilot.mjs',
      'scripts/verify-interop.sh']) {
      mkdirSync(dirname(join(proposed, path)), { recursive: true });
      cpSync(join(candidate, path), join(proposed, path), { recursive: true });
    }
    writeFileSync(join(proposed, consumer), 'modified candidate manifest');
    assert.throws(() => bootstrapInterop(trusted, proposed, reviewedBase), /reviewed digest/);
    assert.throws(() => readFileSync(join(trusted, consumer)), { code: 'ENOENT' });
  } finally {
    rmSync(root, { recursive: true, force: true });
  }
});
