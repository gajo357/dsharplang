// Apply only the reviewed short-output migration to the exact trusted base.
import assert from 'node:assert/strict';
import { constants, closeSync, lstatSync, openSync, readFileSync, writeFileSync } from 'node:fs';
import { createHash } from 'node:crypto';
import { join } from 'node:path';
import { pathToFileURL } from 'node:url';

const reviewedBase = '616e47a1471f9c9a741eedc06122bd7058c41e9f';
const hash = value => createHash('sha256').update(value).digest('hex');

function checkedFile(root, parts) {
  for (let i = 0; i < parts.length; i++) {
    const path = join(root, ...parts.slice(0, i));
    const stat = lstatSync(path);
    assert(stat.isDirectory() && !stat.isSymbolicLink(), 'Unsafe verifier directory');
  }
  const path = join(root, ...parts);
  const stat = lstatSync(path);
  assert(stat.isFile() && !stat.isSymbolicLink(), 'Unsafe verifier file');
  return path;
}

export function migrateCompilerOutput(trusted, candidate, baseSha) {
  if (baseSha !== reviewedBase) return false;
  const specs = [
    [['.github', 'ai', 'verify-compiler.mjs'], '5bd11ece1e62a2147e88542e5607e7e23f92365d698ee96528824bc6e71d6501', 'fe4a2699160cac3062f189f507076b0c701744f854114408dd6323a414521dd1'],
    [['.github', 'ai', 'tests', 'compiler-mount-migration.test.mjs'], 'c287097715f5d993eded9b5686b8989d016b6e148102f8005f3201b6e68d9e22', 'b6d3d27c7229055f2c8b30876b7bf746ce28253a2c3ea19fa4b4baac25eca1b0']
  ];
  // Validate both complete files before changing either one.
  const changes = specs.map(([parts, oldHash, newHash]) => {
    const trustedPath = checkedFile(trusted, parts);
    const candidatePath = checkedFile(candidate, parts);
    const before = readFileSync(trustedPath, 'utf8');
    const proposed = readFileSync(candidatePath, 'utf8');
    assert.equal(hash(before), oldHash, 'Unexpected trusted compiler verifier or fixture');
    assert.equal(hash(proposed), newHash, 'Unexpected candidate compiler verifier or fixture');
    return { trustedPath, before, proposed };
  });
  const [verifier, fixture] = changes;
  const start = verifier.proposed.indexOf('  // Keep the same five-level test path used by the hosted Compiler workflow.');
  const end = verifier.proposed.indexOf('  const features = files(', start);
  assert(start >= 0 && end > start, 'Missing short-output insertion');
  const projected = verifier.proposed.slice(0, start) + verifier.proposed.slice(end);
  const exportLine = 'export CustomBeforeMicrosoftCommonTargets=/w/test-output.targets\n';
  assert.equal(projected.split(exportLine).length, 2, 'Unexpected short-output export count');
  assert.equal(projected.replace(exportLine, ''), verifier.before, 'Migration must only add the reviewed short-output setting');
  const fixtureStart = fixture.proposed.indexOf('// Reconstruct the exact earlier /w-only verifier;');
  const lastLine = "const original = proposed.replaceAll('/w', '/work');";
  const fixtureEnd = fixture.proposed.indexOf(lastLine, fixtureStart) + lastLine.length;
  assert(fixtureStart >= 0 && fixtureEnd >= fixtureStart + lastLine.length, 'Missing legacy fixture projection');
  const legacy = "const proposed = readFileSync(new URL('../verify-compiler.mjs', import.meta.url), 'utf8');\n" + lastLine;
  assert.equal(fixture.proposed.slice(0, fixtureStart) + legacy + fixture.proposed.slice(fixtureEnd), fixture.before,
    'Migration must only adjust the reviewed legacy test fixture');
  for (const { trustedPath, proposed } of changes) {
    const fd = openSync(trustedPath, constants.O_WRONLY | constants.O_TRUNC | constants.O_NOFOLLOW);
    try { writeFileSync(fd, proposed); } finally { closeSync(fd); }
  }
  return true;
}

if (process.argv[1] && import.meta.url === pathToFileURL(process.argv[1]).href) {
  const [trusted, candidate, baseSha] = process.argv.slice(2);
  assert(trusted && candidate && baseSha, 'Expected trusted checkout, candidate checkout and base SHA');
  if (migrateCompilerOutput(trusted, candidate, baseSha))
    console.log('Applied the exact reviewed compiler output migration to the temporary trusted harness.');
}
