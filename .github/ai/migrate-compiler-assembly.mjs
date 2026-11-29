// Apply only the reviewed assembly-name change to the exact trusted base.
import assert from 'node:assert/strict';
import { constants, closeSync, lstatSync, openSync, readFileSync, writeFileSync } from 'node:fs';
import { createHash } from 'node:crypto';
import { join } from 'node:path';
import { pathToFileURL } from 'node:url';

const reviewedBase = '77835086a216aee22fc42c6aeab0061db7cccb5e';
const hash = value => createHash('sha256').update(value).digest('hex');

function checkedFile(root, parts) {
  for (let i = 0; i < parts.length; i++) {
    const stat = lstatSync(join(root, ...parts.slice(0, i)));
    assert(stat.isDirectory() && !stat.isSymbolicLink(), 'Unsafe verifier directory');
  }
  const path = join(root, ...parts);
  const stat = lstatSync(path);
  assert(stat.isFile() && !stat.isSymbolicLink(), 'Unsafe verifier file');
  return path;
}

export function migrateCompilerAssembly(trusted, candidate, baseSha) {
  if (baseSha !== reviewedBase) return false;
  const specs = [
    [['.github', 'ai', 'verify-compiler.mjs'], 'fe4a2699160cac3062f189f507076b0c701744f854114408dd6323a414521dd1', '36830fa6c3053e1b425e30ae5a09cc02134a7e2d5cbbafd22d483bf4ca0c0831'],
    [['.github', 'ai', 'tests', 'compiler-output-migration.test.mjs'], '29dfff169e8a488b83532217bb8694a703b589047160c6ea2676e3d42ea159f3', '919342b71bf633b54046d67e33c063bf5b5320087d2c56dcbbb6f33c78b4ae87']
  ];
  // Validate both complete files before making any change.
  const changes = specs.map(([parts, oldHash, newHash]) => {
    const trustedPath = checkedFile(trusted, parts);
    const candidatePath = checkedFile(candidate, parts);
    const before = readFileSync(trustedPath, 'utf8');
    const proposed = readFileSync(candidatePath, 'utf8');
    assert.equal(hash(before), oldHash, 'Unexpected trusted verifier or fixture');
    assert.equal(hash(proposed), newHash, 'Unexpected candidate verifier or fixture');
    return { trustedPath, before, proposed };
  });
  const [verifier, fixture] = changes;
  const line = '    <AssemblyName>T</AssemblyName>\n';
  assert.equal(verifier.proposed.split(line).length, 2, 'Unexpected assembly-name insertion count');
  assert.equal(verifier.proposed.replace(line, ''), verifier.before, 'Migration must only shorten the test assembly name');
  const start = fixture.proposed.indexOf('// Project away the later assembly-name-only migration');
  const end = fixture.proposed.indexOf("const start = proposed.indexOf(", start);
  const oldLine = "const proposed = readFileSync(new URL('../verify-compiler.mjs', import.meta.url), 'utf8');\n";
  assert(start >= 0 && end > start, 'Missing historical fixture projection');
  assert.equal(fixture.proposed.slice(0, start) + oldLine + fixture.proposed.slice(end), fixture.before,
    'Migration must only adjust the historical fixture projection');
  for (const { trustedPath, proposed } of changes) {
    const fd = openSync(trustedPath, constants.O_WRONLY | constants.O_TRUNC | constants.O_NOFOLLOW);
    try { writeFileSync(fd, proposed); } finally { closeSync(fd); }
  }
  return true;
}

if (process.argv[1] && import.meta.url === pathToFileURL(process.argv[1]).href) {
  const [trusted, candidate, baseSha] = process.argv.slice(2);
  assert(trusted && candidate && baseSha, 'Expected trusted checkout, candidate checkout and base SHA');
  if (migrateCompilerAssembly(trusted, candidate, baseSha))
    console.log('Applied the exact reviewed compiler assembly-name migration to the temporary trusted harness.');
}
