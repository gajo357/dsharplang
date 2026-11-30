// Apply only the reviewed runtime test-output path to the exact trusted base.
import assert from 'node:assert/strict';
import { constants, closeSync, lstatSync, openSync, readFileSync, writeFileSync } from 'node:fs';
import { createHash } from 'node:crypto';
import { join } from 'node:path';
import { pathToFileURL } from 'node:url';

const reviewedBase = 'a54fad79136f2a19efcd4952bb77d4ed3d6aa803';
const oldHash = 'fa6aa67d134140f6d65838cc27361ec80426fe64e4529f65535b4e8b81195542';
const newHash = '54069791549f4f943b16696c02ca596fce738dd198a370bf65498a4640c677f0';
const hash = value => createHash('sha256').update(value).digest('hex');
const oldPath = '<OutputPath>../../r/bin/$(Configuration)/</OutputPath>';
const newPath = `<OutputPath Condition="'$(Configuration)' == 'Release'">../../r/</OutputPath>
    <OutputPath Condition="'$(Configuration)' != 'Release'">../../r/bin/$(Configuration)/</OutputPath>`;

function project(root) {
  for (const path of [root, join(root, 'tests'), join(root, 'tests/DSharp.Runtime.Tests')]) {
    const stat = lstatSync(path);
    assert(stat.isDirectory() && !stat.isSymbolicLink(), 'Unsafe runtime project directory');
  }
  const path = join(root, 'tests/DSharp.Runtime.Tests/DSharp.Runtime.Tests.csproj');
  const stat = lstatSync(path);
  assert(stat.isFile() && !stat.isSymbolicLink(), 'Unsafe runtime project file');
  return path;
}

export function migrateRuntimeOutput(trusted, candidate, baseSha) {
  if (baseSha !== reviewedBase) return false;
  const trustedPath = project(trusted), candidatePath = project(candidate);
  const before = readFileSync(trustedPath, 'utf8');
  const proposed = readFileSync(candidatePath, 'utf8');
  assert.equal(hash(before), oldHash, 'Unexpected trusted runtime project');
  assert.equal(hash(proposed), newHash, 'Unexpected candidate runtime project');
  assert.equal(before.split(oldPath).length, 2, 'Unexpected runtime output path count');
  assert.equal(before.replace(oldPath, newPath), proposed, 'Migration must change only the runtime output path');
  const fd = openSync(trustedPath, constants.O_WRONLY | constants.O_TRUNC | constants.O_NOFOLLOW);
  try { writeFileSync(fd, proposed); } finally { closeSync(fd); }
  return true;
}

if (process.argv[1] && import.meta.url === pathToFileURL(process.argv[1]).href) {
  const [trusted, candidate, baseSha] = process.argv.slice(2);
  assert(trusted && candidate && baseSha, 'Expected trusted checkout, candidate checkout and base SHA');
  if (migrateRuntimeOutput(trusted, candidate, baseSha))
    console.log('Applied the exact reviewed runtime test-output migration to the temporary trusted harness.');
}
