// One-time partition migration for the exact base whose raw report overflowed.
import assert from 'node:assert/strict';
import { constants, closeSync, existsSync, lstatSync, mkdirSync, openSync, readFileSync, writeFileSync } from 'node:fs';
import { createHash } from 'node:crypto';
import { join } from 'node:path';
import { pathToFileURL } from 'node:url';
const base = 'f1b26f3ddb2ca67b217357405fa5b540676cce3b';
const digest = bytes => createHash('sha256').update(bytes).digest('hex');
const files = [
  ['.github/ai/verify-compiler.mjs','36830fa6c3053e1b425e30ae5a09cc02134a7e2d5cbbafd22d483bf4ca0c0831','eb17423950328e8de6b40ac38ffda07370444e2bb711353dd092c189ecf966d8'],
  ['.github/ai/tests/compiler-mount-migration.test.mjs','b6d3d27c7229055f2c8b30876b7bf746ce28253a2c3ea19fa4b4baac25eca1b0','814a2a2197a24d923b790909180e67db386fa388efc86f61b832507b9f6e0492'],
  ['.github/ai/tests/compiler-output-migration.test.mjs','919342b71bf633b54046d67e33c063bf5b5320087d2c56dcbbb6f33c78b4ae87','ad8cd6ce57722eaff8cde91a4682e1012bf9f5dacf42091079f060072fd1adbf'],
  ['.github/ai/tests/compiler-assembly-migration.test.mjs','93b17f82d5a156b2780000c5934ba032d74ab0eb636c492e6ceed6e3a8d41d61','73744ea1a0db0d47f4477853e7acb014c57c307770a0530a2474caac70ce3904']
];
const snapshots = [
  ['.github/ai/tests/fixtures/prepartition-verifier.txt',files[0][1]],
  ['.github/ai/tests/fixtures/prepartition-mount-test.txt',files[1][1]],
  ['.github/ai/tests/fixtures/prepartition-output-test.txt',files[2][1]]
];
function directory(root, parts) {
  for (let i=0; i<=parts.length; i++) {
    const stat=lstatSync(join(root,...parts.slice(0,i)));
    assert(stat.isDirectory() && !stat.isSymbolicLink(),'Unsafe verifier directory');
  }
}
function file(root, path) {
  const parts=path.split('/'); directory(root,parts.slice(0,-1));
  const full=join(root,path), stat=lstatSync(full);
  assert(stat.isFile() && !stat.isSymbolicLink(),'Unsafe verifier file'); return full;
}
export function migrateCompilerPartitions(trusted,candidate,baseSha) {
  if(baseSha!==base) return false;
  const changes=files.map(([path,oldHash,newHash])=>{
    const destination=file(trusted,path), source=file(candidate,path);
    const before=readFileSync(destination), proposed=readFileSync(source);
    assert.equal(digest(before),oldHash,'Unexpected trusted verifier or fixture');
    assert.equal(digest(proposed),newHash,'Unexpected candidate verifier or fixture');
    return {destination,proposed};
  });
  directory(trusted,['.github','ai','tests']);
  const destinationDir=join(trusted,'.github/ai/tests/fixtures');
  assert(!existsSync(destinationDir),'Unexpected trusted fixture directory');
  const additions=snapshots.map(([path,expected])=>{
    const source=file(candidate,path), contents=readFileSync(source);
    assert.equal(digest(contents),expected,'Unexpected historical snapshot');
    return {path,contents};
  });
  // Validate all paths and contents before writing any file.
  mkdirSync(destinationDir);
  for(const {path,contents} of additions) {
    const fd=openSync(join(trusted,path),constants.O_WRONLY|constants.O_CREAT|constants.O_EXCL|constants.O_NOFOLLOW,0o644);
    try { writeFileSync(fd,contents); } finally { closeSync(fd); }
  }
  for(const {destination,proposed} of changes) {
    const fd=openSync(destination,constants.O_WRONLY|constants.O_TRUNC|constants.O_NOFOLLOW);
    try { writeFileSync(fd,proposed); } finally { closeSync(fd); }
  }
  return true;
}
if(process.argv[1] && import.meta.url===pathToFileURL(process.argv[1]).href) {
  const [trusted,candidate,baseSha]=process.argv.slice(2);
  assert(trusted && candidate && baseSha,'Expected trusted checkout, candidate checkout and base SHA');
  if(migrateCompilerPartitions(trusted,candidate,baseSha)) console.log('Applied exact reviewed compiler partition migration.');
}
