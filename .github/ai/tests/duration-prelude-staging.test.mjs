import assert from 'node:assert/strict';
import { test } from 'node:test';
import { mkdirSync, mkdtempSync, readFileSync, rmSync, symlinkSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { dirname, join } from 'node:path';
import { stageDurationPreludeResource } from '../duration-prelude-resource.mjs';

const relativePrelude = 'src/DSharp.Compiler/Prelude/Duration.ds';

function put(root, path, contents) {
  const destination = join(root, path);
  mkdirSync(dirname(destination), { recursive: true });
  writeFileSync(destination, contents);
  return destination;
}

test('duration prelude staging overlays only the exact candidate source bytes', () => {
  const root = mkdtempSync(join(tmpdir(), 'dsharp-prelude-stage-'));
  try {
    const candidate = join(root, 'candidate');
    const stage = join(root, 'stage');
    mkdirSync(candidate); mkdirSync(stage);
    const replacement = Buffer.from([0, 13, 10, 0xc3, 0xa9, 255]);
    put(candidate, relativePrelude, replacement);
    put(candidate, 'src/DSharp.Compiler/Prelude/Other.ds', 'untrusted other');
    put(stage, relativePrelude, 'old trusted bytes');
    put(stage, 'src/DSharp.Compiler/Prelude/Other.ds', 'trusted other');
    put(stage, 'tests/features/Existing.cs', 'trusted test');
    assert.throws(() => stageDurationPreludeResource(candidate, candidate));
    stageDurationPreludeResource(candidate, stage);
    assert.deepEqual(readFileSync(join(stage, relativePrelude)), replacement);
    assert.equal(readFileSync(join(stage, 'src/DSharp.Compiler/Prelude/Other.ds'), 'utf8'), 'trusted other');
    assert.equal(readFileSync(join(stage, 'tests/features/Existing.cs'), 'utf8'), 'trusted test');
    // A missing candidate must not leave the trusted bytes silently in use.
    rmSync(join(candidate, relativePrelude));
    assert.throws(() => stageDurationPreludeResource(candidate, stage));
  } finally { rmSync(root, { recursive: true, force: true }); }
});

test('duration prelude staging rejects source and destination symlinks and unsafe paths', () => {
  const root = mkdtempSync(join(tmpdir(), 'dsharp-prelude-links-'));
  try {
    const candidate = join(root, 'candidate');
    const stage = join(root, 'stage');
    const outside = join(root, 'outside');
    mkdirSync(candidate); mkdirSync(stage); mkdirSync(outside);
    const source = put(candidate, relativePrelude, 'safe');
    const outsideFile = put(outside, 'Duration.ds', 'outside unchanged');
    rmSync(source);
    symlinkSync(outsideFile, source);
    assert.throws(() => stageDurationPreludeResource(candidate, stage));
    rmSync(source);
    put(candidate, relativePrelude, 'safe');
    const sourceParent = dirname(source);
    rmSync(sourceParent, { recursive: true });
    symlinkSync(outside, sourceParent, 'dir');
    assert.throws(() => stageDurationPreludeResource(candidate, stage));
    rmSync(sourceParent);
    put(candidate, relativePrelude, 'safe');
    const destination = put(stage, relativePrelude, 'stage original');
    rmSync(destination);
    symlinkSync(outsideFile, destination);
    assert.throws(() => stageDurationPreludeResource(candidate, stage));
    assert.equal(readFileSync(outsideFile, 'utf8'), 'outside unchanged');
    rmSync(destination);
    rmSync(dirname(destination), { recursive: true });
    symlinkSync(outside, dirname(destination), 'dir');
    assert.throws(() => stageDurationPreludeResource(candidate, stage));
    assert.equal(readFileSync(outsideFile, 'utf8'), 'outside unchanged');
    const candidateAlias = join(root, 'candidate-alias');
    symlinkSync(candidate, candidateAlias, 'dir');
    assert.throws(() => stageDurationPreludeResource(candidateAlias, stage));
  } finally { rmSync(root, { recursive: true, force: true }); }
});

test('duration staging rejects a symlink in a root ancestor', () => {
  const root = mkdtempSync(join(tmpdir(), 'duration-prelude-ancestor-'));
  try {
    const real = join(root, 'real');
    const candidate = join(real, 'candidate');
    const stage = join(root, 'stage');
    mkdirSync(candidate, { recursive: true }); mkdirSync(stage);
    put(candidate, relativePrelude, 'safe');
    symlinkSync(real, join(root, 'alias'), 'dir');
    assert.throws(() => stageDurationPreludeResource(join(root, 'alias', 'candidate'), stage));
  } finally { rmSync(root, { recursive: true, force: true }); }
});
