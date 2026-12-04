import test from 'node:test';
import assert from 'node:assert/strict';
import { cpSync, mkdirSync, mkdtempSync, readFileSync, rmSync, symlinkSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { fileURLToPath } from 'node:url';
import { assertNewFeatureDiscovered, stageHttp } from '../verify-http.mjs';

const repository = fileURLToPath(new URL('../../..', import.meta.url));
function fixture() {
  const root = mkdtempSync(join(tmpdir(), 'http-stage-test-'));
  const trusted = join(root, 'trusted'), candidate = join(root, 'candidate'), stage = join(root, 'stage');
  for (const directory of [trusted, candidate, stage]) mkdirSync(directory);
  for (const path of ['global.json', 'Directory.Build.props', 'NuGet.Config', 'src/DSharp.Runtime.Http', 'tests/DSharp.Runtime.Http.Tests', 'tests/http-hosts', 'tests/http-features']) {
    for (const target of [trusted, candidate]) cpSync(join(repository,path),join(target,path),{recursive:true,filter:p=>!/(?:^|\/)(?:bin|obj)$/.test(p)});
  }
  return {root, trusted, candidate, stage};
}
test('HTTP staging keeps trusted files and requires new feature for changed source', () => {
  const f=fixture();
  try {
    const source='src/DSharp.Runtime.Http/HttpSetupProbe.cs';
    writeFileSync(join(f.candidate,source), readFileSync(join(f.candidate,source),'utf8')+'\n// changed\n');
    assert.throws(()=>stageHttp(f.trusted,f.candidate,f.stage),/new HTTP feature/);
    writeFileSync(join(f.candidate,'tests/http-features/New.cs'),'class New {}');
    const result=stageHttp(f.trusted,f.candidate,f.stage);
    assert.equal(result.sourceChanged,true);
    assert.equal(result.addedFeatures.length,1);
    assert.throws(()=>assertNewFeatureDiscovered(1,1),/newly discovered/);
    assert.doesNotThrow(()=>assertNewFeatureDiscovered(1,2));
  } finally { rmSync(f.root,{recursive:true,force:true}); }
});
test('HTTP staging rejects changed trusted files, deleted features and symlinks', () => {
  for (const mutation of ['config','manifest','baseline','host','feature','symlink']) {
    const f=fixture();
    try {
      const file={config:'global.json', manifest:'src/DSharp.Runtime.Http/DSharp.Runtime.Http.csproj', baseline:'tests/DSharp.Runtime.Http.Tests/HttpSetupTests.cs', host:'tests/http-hosts/Shared/FactoryProbeRegistration.cs', feature:'tests/http-features/IndependentHostsTests.cs', symlink:'tests/http-features/IndependentHostsTests.cs'}[mutation];
      if(mutation==='symlink') { rmSync(join(f.candidate,file)); symlinkSync('/tmp',join(f.candidate,file)); }
      else if(mutation==='feature') rmSync(join(f.candidate,file));
      else writeFileSync(join(f.candidate,file),'tampered');
      assert.throws(()=>stageHttp(f.trusted,f.candidate,f.stage),undefined,mutation);
    } finally { rmSync(f.root,{recursive:true,force:true}); }
  }
});
