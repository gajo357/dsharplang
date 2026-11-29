// Apply only the reviewed path-only migration to the exact trusted base.
import assert from 'node:assert/strict';
import { constants, closeSync, lstatSync, openSync, readFileSync, writeFileSync } from 'node:fs';
import { createHash } from 'node:crypto';
import { join } from 'node:path';
import { pathToFileURL } from 'node:url';

const reviewedBase = '9dab04059a59c546d7985c641de1b931cab7b506';
const oldHash = '064aa81a10de29c75d5151b6ff39af64aa109f36b68222132584cc49823efc0a';
const newHash = '5bd11ece1e62a2147e88542e5607e7e23f92365d698ee96528824bc6e71d6501';
const hash = value => createHash('sha256').update(value).digest('hex');

function verifier(root) {
  for (const path of [root, join(root, '.github'), join(root, '.github/ai')]) {
    const stat = lstatSync(path);
    assert(stat.isDirectory() && !stat.isSymbolicLink(), 'Unsafe verifier directory');
  }
  const path = join(root, '.github/ai/verify-compiler.mjs');
  const stat = lstatSync(path);
  assert(stat.isFile() && !stat.isSymbolicLink(), 'Unsafe verifier file');
  return path;
}

export function migrateCompilerMount(trusted, candidate, baseSha) {
  if (baseSha !== reviewedBase) return false;
  const trustedPath = verifier(trusted);
  const candidatePath = verifier(candidate);
  const before = readFileSync(trustedPath, 'utf8');
  const proposed = readFileSync(candidatePath, 'utf8');
  assert.equal(hash(before), oldHash, 'Unexpected trusted compiler verifier');
  assert.equal(hash(proposed), newHash, 'Unexpected candidate compiler verifier');
  assert.equal(before.split('/work').length - 1, 4, 'Unexpected compiler mount count');
  assert.equal(before.replaceAll('/work', '/w'), proposed, 'Migration must change only the compiler mount');
  const fd = openSync(trustedPath, constants.O_WRONLY | constants.O_TRUNC | constants.O_NOFOLLOW);
  try { writeFileSync(fd, proposed); } finally { closeSync(fd); }
  return true;
}

if (process.argv[1] && import.meta.url === pathToFileURL(process.argv[1]).href) {
  const [trusted, candidate, baseSha] = process.argv.slice(2);
  assert(trusted && candidate && baseSha, 'Expected trusted checkout, candidate checkout and base SHA');
  if (migrateCompilerMount(trusted, candidate, baseSha))
    console.log('Applied the exact reviewed compiler mount migration to the temporary trusted harness.');
}
