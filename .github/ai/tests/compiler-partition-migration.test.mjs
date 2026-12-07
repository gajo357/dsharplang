import assert from 'node:assert/strict';
import { createHash } from 'node:crypto';
import { mkdtempSync, mkdirSync, readFileSync, renameSync, rmSync, symlinkSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import test from 'node:test';
import { migrateCompilerPartitions } from '../migrate-compiler-partitions.mjs';

const base='f1b26f3ddb2ca67b217357405fa5b540676cce3b';
const root=new URL('../../..',import.meta.url).pathname;
const paths=['.github/ai/verify-compiler.mjs','.github/ai/tests/compiler-mount-migration.test.mjs','.github/ai/tests/compiler-output-migration.test.mjs','.github/ai/tests/compiler-assembly-migration.test.mjs'];
const snapshots=['.github/ai/tests/fixtures/prepartition-verifier.txt','.github/ai/tests/fixtures/prepartition-mount-test.txt','.github/ai/tests/fixtures/prepartition-output-test.txt'];
const proposed=paths.map(p=>readFileSync(join(root,p),'utf8'));
// Reconstruct the exact pre-Duration verifier for this historical migration.
proposed[0]=proposed[0]
 .replace("import { stageDurationPreludeResource } from './duration-prelude-resource.mjs';\n",'')
 .replace('  stageDurationPreludeResource(candidate, stage);\n','');
const originals=snapshots.map(p=>readFileSync(join(root,p),'utf8'));
originals.push(proposed[3].replace("readFileSync(new URL('./fixtures/prepartition-verifier.txt', import.meta.url), 'utf8')", "readFileSync(new URL('../verify-compiler.mjs', import.meta.url), 'utf8')").replace("readFileSync(new URL('./fixtures/prepartition-output-test.txt', import.meta.url), 'utf8')", "readFileSync(new URL('./compiler-output-migration.test.mjs', import.meta.url), 'utf8')"));
function fixture(){
 const dir=mkdtempSync(join(tmpdir(),'compiler-partition-migration-')),trusted=join(dir,'trusted'),candidate=join(dir,'candidate');
 for(const d of [trusted,candidate])mkdirSync(join(d,'.github/ai/tests'),{recursive:true});
 mkdirSync(join(candidate,'.github/ai/tests/fixtures'));
 for(let i=0;i<paths.length;i++){writeFileSync(join(trusted,paths[i]),originals[i]);writeFileSync(join(candidate,paths[i]),proposed[i]);}
 for(const p of snapshots)writeFileSync(join(candidate,p),readFileSync(join(root,p)));
 return {dir,trusted,candidate};
}
test('exact base migrates pinned verifier and historical fixtures',()=>{
 const f=fixture();try{
  assert.equal(migrateCompilerPartitions(f.trusted,f.candidate,'0'.repeat(40)),false);
  assert.deepEqual(paths.map(p=>readFileSync(join(f.trusted,p),'utf8')),originals);
  assert.equal(migrateCompilerPartitions(f.trusted,f.candidate,base),true);
  assert.deepEqual(paths.map(p=>readFileSync(join(f.trusted,p),'utf8')),proposed);
  for(let i=0;i<snapshots.length;i++)assert.equal(readFileSync(join(f.trusted,snapshots[i]),'utf8'),originals[i]);
  assert.throws(()=>migrateCompilerPartitions(f.trusted,f.candidate,base),/Unexpected trusted/);
 }finally{rmSync(f.dir,{recursive:true,force:true});}
});
test('unexpected trusted, candidate or snapshot bytes fail before writing',()=>{
 for(const [side,p] of [...paths.map(p=>['trusted',p]),...paths.map(p=>['candidate',p]),...snapshots.map(p=>['candidate',p])]){
  const f=fixture();try{
   const target=join(f[side],p);writeFileSync(target,readFileSync(target,'utf8')+'\n// changed\n');
   const before=paths.map(x=>readFileSync(join(f.trusted,x),'utf8'));
   assert.throws(()=>migrateCompilerPartitions(f.trusted,f.candidate,base),/Unexpected/);
   assert.deepEqual(paths.map(x=>readFileSync(join(f.trusted,x),'utf8')),before);
   assert.throws(()=>readFileSync(join(f.trusted,snapshots[0])),/ENOENT/);
  }finally{rmSync(f.dir,{recursive:true,force:true});}
 }
});
test('symlinked files, directories and existing destination are rejected',()=>{
 for(const [side,p] of [['trusted',paths[0]],['candidate',paths[0]],['candidate',snapshots[0]],['trusted','.github/ai/tests'],['candidate','.github/ai/tests/fixtures']]){
  const f=fixture();try{
   const target=join(f[side],p),saved=target+'.saved';renameSync(target,saved);symlinkSync(saved,target,p.endsWith('.mjs')||p.endsWith('.txt')?'file':'dir');
   assert.throws(()=>migrateCompilerPartitions(f.trusted,f.candidate,base),/Unsafe verifier/);
  }finally{rmSync(f.dir,{recursive:true,force:true});}
 }
 const f=fixture();try{mkdirSync(join(f.trusted,'.github/ai/tests/fixtures'));assert.throws(()=>migrateCompilerPartitions(f.trusted,f.candidate,base),/Unexpected trusted fixture/);}finally{rmSync(f.dir,{recursive:true,force:true});}
});
test('CI pins migration and trusted exact base',()=>{
 const source=readFileSync(new URL('../migrate-compiler-partitions.mjs',import.meta.url));
 const workflow=readFileSync(new URL('../../workflows/ci.yml',import.meta.url),'utf8');
 assert(workflow.includes(createHash('sha256').update(source).digest('hex')+'  candidate/.github/ai/migrate-compiler-partitions.mjs'));
 assert(workflow.includes('"'+base+'"'));assert(workflow.includes('git -C trusted rev-parse HEAD'));
});
