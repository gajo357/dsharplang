import assert from 'node:assert/strict';
import { mkdirSync, mkdtempSync, rmSync, symlinkSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { dirname, join } from 'node:path';
import { test } from 'node:test';
import { reviewedDigest } from '../verify-interop.mjs';

test('accepts only a bounded regular lowercase fixture digest', () => {
  const root = mkdtempSync(join(tmpdir(), 'interop-digest-test-'));
  try {
    const file = join(root, 'tests/interop-fixtures/ManagedProbe/expected.sha256');
    mkdirSync(dirname(file), { recursive: true });
    const digest = 'a'.repeat(64);
    writeFileSync(file, `${digest}\n`);
    assert.equal(reviewedDigest(root), digest);
    writeFileSync(file, `${digest.toUpperCase()}\n`);
    assert.throws(() => reviewedDigest(root), /Invalid fixture digest/);
    writeFileSync(file, `${digest}\n\n`);
    assert.throws(() => reviewedDigest(root), /Invalid fixture digest size/);
    rmSync(file);
    symlinkSync('missing', file);
    assert.throws(() => reviewedDigest(root), /Unsafe file path/);
  } finally {
    rmSync(root, { recursive: true, force: true });
  }
});
