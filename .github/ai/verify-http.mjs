// Trusted orchestration: candidate runtime code runs only in an offline container.
import assert from 'node:assert/strict';
import { copyFileSync, existsSync, lstatSync, mkdirSync, mkdtempSync, readFileSync, rmSync, unlinkSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { dirname, join, parse, relative, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';
import { spawnSync } from 'node:child_process';
import { compilerResults, files } from '../../scripts/validation.mjs';

const trusted = fileURLToPath(new URL('../..', import.meta.url));
const runtimeSource = 'src/DSharp.Runtime.Http';
const hosts = 'tests/http-hosts';
const baselineTests = 'tests/DSharp.Runtime.Http.Tests';
const featureTests = 'tests/http-features';
// Never follow a symlink in any component, even above the requested root. A
// missing suffix may be created only after all existing ancestors were checked.
function safePath(path, allowMissing = false) {
  const absolute = resolve(path);
  const root = parse(absolute).root;
  let current = root;
  for (const component of absolute.slice(root.length).split('/').filter(Boolean)) {
    current = join(current, component);
    let stat;
    try { stat = lstatSync(current); }
    catch (error) {
      if (allowMissing && error.code === 'ENOENT') return;
      throw error;
    }
    assert(!stat.isSymbolicLink(), `Unsafe symlink: ${current}`);
    if (current !== absolute) assert(stat.isDirectory(), `Unsafe ancestor: ${current}`);
  }
}

function copy(source, destination) {
  safePath(source);
  assert(lstatSync(source).isFile(), `Unsafe source: ${source}`);
  safePath(destination, true);
  mkdirSync(dirname(destination), { recursive: true });
  safePath(destination, true);
  copyFileSync(source, destination);
}

// Verify every existing path component rather than following an ancestor symlink.
function checkedDirectory(root, path, required) {
  safePath(root);
  let current = root;
  assert(lstatSync(current).isDirectory() && !lstatSync(current).isSymbolicLink(), 'Unsafe root');
  for (const component of path.split('/')) {
    current = join(current, component);
    if (!existsSync(current)) {
      // existsSync is false for dangling links; lstat must still reject those.
      try { lstatSync(current); throw new Error(`Unsafe path: ${current}`); }
      catch (error) { if (error.code !== 'ENOENT') throw error; }
      assert(!required, `Missing directory: ${current}`);
      return false;
    }
    const stat = lstatSync(current);
    assert(stat.isDirectory() && !stat.isSymbolicLink(), `Unsafe directory: ${current}`);
  }
  return true;
}

// Trusted manifests, baseline tests and host fixtures are immutable. Only optional
// source and newly added feature tests may come from the candidate.
export function stageHttp(trustedRoot, candidateRoot, stage) {
  for (const root of [trustedRoot, candidateRoot, stage]) {
    safePath(root); assert(lstatSync(root).isDirectory(), 'Unsafe stage root');
  }
  for (const name of ['global.json', 'Directory.Build.props', 'NuGet.Config']) {
    safePath(join(trustedRoot, name));
    safePath(join(candidateRoot, name));
    assert(readFileSync(join(trustedRoot, name)).equals(readFileSync(join(candidateRoot, name))), 'HTTP trusted configuration modified: ' + name);
    copy(join(trustedRoot, name), join(stage, name));
  }
  for (const path of [runtimeSource, baselineTests, hosts]) {
    assert(checkedDirectory(trustedRoot, path, true));
    assert(checkedDirectory(candidateRoot, path, true));
    const before = files(join(trustedRoot, path));
    const after = files(join(candidateRoot, path));
    const isEditable = p => p.startsWith(runtimeSource + '/') && p.endsWith('.cs');
    const immutable = before.map(p => relative(trustedRoot,p)).filter(p => !isEditable(p));
    const proposed = after.map(p => relative(candidateRoot,p)).filter(p => !isEditable(p));
    assert.deepEqual(proposed, immutable, 'HTTP trusted file set changed');
    for (const path of immutable) {
      assert(readFileSync(join(trustedRoot,path)).equals(readFileSync(join(candidateRoot,path))), 'HTTP trusted file modified: ' + path);
      copy(join(trustedRoot,path),join(stage,path));
    }
  }
  const oldSource=files(join(trustedRoot,runtimeSource)).filter(p=>p.endsWith('.cs'));
  const newSource=files(join(candidateRoot,runtimeSource)).filter(p=>p.endsWith('.cs'));
  assert(newSource.length, 'No candidate HTTP source');
  const oldPaths=oldSource.map(p=>relative(trustedRoot,p));
  const newPaths=newSource.map(p=>relative(candidateRoot,p));
  const sourceChanged=oldPaths.length !== newPaths.length || oldPaths.some((p,i)=>p!==newPaths[i] || !readFileSync(join(trustedRoot,p)).equals(readFileSync(join(candidateRoot,p))));
  for (const source of newSource) copy(source,join(stage,relative(candidateRoot,source)));
  assert(checkedDirectory(candidateRoot,featureTests,true));
  const hasTrusted=checkedDirectory(trustedRoot,featureTests,false);
  const existing=hasTrusted ? files(join(trustedRoot,featureTests)).filter(p=>p.endsWith('.cs')) : [];
  const candidate=files(join(candidateRoot,featureTests)).filter(p=>p.endsWith('.cs'));
  assert(candidate.length, 'No HTTP feature test source');
  const candidatePaths=new Set(candidate.map(p=>relative(candidateRoot,p)));
  for(const source of existing) {
    const path=relative(trustedRoot,source);
    assert(candidatePaths.has(path), 'Deleted trusted HTTP feature: '+path);
    assert(readFileSync(source).equals(readFileSync(join(candidateRoot,path))), 'Modified trusted HTTP feature: '+path);
    copy(source,join(stage,path));
  }
  const existingPaths=new Set(existing.map(p=>relative(trustedRoot,p)));
  const addedFeatures=candidate.map(p=>relative(candidateRoot,p)).filter(p=>!existingPaths.has(p));
  assert(!sourceChanged || addedFeatures.length>0, 'HTTP source changes require a new HTTP feature test');
  for(const source of candidate) { const path=relative(candidateRoot,source); if(!existingPaths.has(path)) copy(source,join(stage,path)); }
  return {sourceChanged,existingFeatureCount:existing.length,addedFeatures};
}

// When source changes, new feature files must add discovered tests, not merely
// exist. The prior count comes from a separate run of only trusted feature files.
export function assertNewFeatureDiscovered(prior, aggregate) {
  assert(Number.isSafeInteger(prior) && prior >= 0 && Number.isSafeInteger(aggregate) && aggregate > prior,
    'HTTP source changes require at least one newly discovered passing feature test');
}

function run(command, args, options = {}) {
  const result = spawnSync(command, args, { stdio: 'inherit', ...options });
  if (result.error) throw result.error;
  assert(result.status === 0, `${command} failed (${result.status ?? result.signal})`);
}

function main() {
  assert(process.argv.length === 4, 'Usage: verify-http.mjs <candidateRoot> <reports>');
  const candidate = resolve(process.argv[2]);
  const reports = resolve(process.argv[3]);
  safePath(candidate);
  assert(lstatSync(candidate).isDirectory(), 'Unsafe candidate root');
  safePath(reports, true);
  mkdirSync(reports, { recursive: true });
  safePath(reports);
  assert(lstatSync(reports).isDirectory() && !lstatSync(reports).isSymbolicLink(), 'Unsafe reports directory');
  for (const name of ['http-baseline.trx', 'http-prior-features.trx', 'http-features.trx', 'http.json']) {
    const path = join(reports, name);
    try { unlinkSync(path); } catch (error) { if (error.code !== 'ENOENT') throw error; }
  }
  const evidence = { attempted: true, build: 'failure' };
  let config;
  try {
    const cache = resolve(process.env.AI_NUGET_CACHE || join(dirname(reports), 'dsharp-nuget-cache'));
    safePath(cache, true);
    mkdirSync(cache, { recursive: true });
    safePath(cache);
    const keys = ['PATH', 'HOME', 'DOTNET_ROOT', 'DOTNET_CLI_HOME', 'XDG_RUNTIME_DIR', 'HTTP_PROXY', 'HTTPS_PROXY', 'NO_PROXY', 'http_proxy', 'https_proxy', 'no_proxy', 'SSL_CERT_FILE'];
    const env = Object.fromEntries(keys.filter(k => process.env[k] !== undefined).map(k => [k, process.env[k]]));
    Object.assign(env, { NUGET_PACKAGES: cache, DOTNET_CLI_TELEMETRY_OPTOUT: '1' });
    run('dotnet', ['restore', join(trusted, baselineTests, 'DSharp.Runtime.Http.Tests.csproj'), '--locked-mode', '--packages', cache], { cwd: trusted, env });
    config = mkdtempSync(join(tmpdir(), 'dsharp-http-candidate-'));
    const baselineStage = join(config, 'baseline'); mkdirSync(baselineStage);
    const selection = stageHttp(trusted, candidate, baselineStage);
    const uid = process.getuid(), gid = process.getgid();
    assert(uid > 0, 'Verifier requires a non-root host user');
    writeFileSync(join(config, 'passwd'), `root:x:0:0:root:/root:/bin/bash\nverifier:x:${uid}:${gid}:verifier:/tmp/home:/bin/bash\n`);
    writeFileSync(join(config, 'group'), `root:x:0:\nverifier:x:${gid}:\n`);
    writeFileSync(join(config, 'nsswitch.conf'), 'passwd: files\ngroup: files\nhosts: files dns\n');
    const imagePath = join(trusted, '.github/ai/compiler-image.txt');
    safePath(imagePath);
    assert(lstatSync(imagePath).isFile(), 'Unsafe image pin');
    const image = readFileSync(imagePath, 'utf8').trim();
    assert(/^mcr\.microsoft\.com\/dotnet\/sdk@sha256:[0-9a-f]{64}$/.test(image), 'Unpinned verification image');
    const baselineScript = `set -euo pipefail
cd /work
test "$(dotnet --version)" = 11.0.100
dotnet restore tests/DSharp.Runtime.Http.Tests/DSharp.Runtime.Http.Tests.csproj --locked-mode --packages /packages --source /packages -p:NuGetAudit=false
if grep -q '"Microsoft.AspNetCore.App"' tests/http-hosts/Generic/obj/project.assets.json; then
  echo 'Generic host unexpectedly references ASP.NET' >&2
  exit 1
fi
dotnet build tests/DSharp.Runtime.Http.Tests/DSharp.Runtime.Http.Tests.csproj --no-restore -c Release
echo success > build-status
dotnet test tests/DSharp.Runtime.Http.Tests --no-build --no-restore -c Release --logger 'trx;LogFileName=http-baseline.trx' --results-directory /work/results
`;
    const featureScript = `set -euo pipefail
cd /work
test "$(dotnet --version)" = 11.0.100
dotnet restore tests/DSharp.Runtime.Http.Tests/DSharp.Runtime.Http.Tests.csproj --locked-mode --packages /packages --source /packages -p:NuGetAudit=false
dotnet test tests/DSharp.Runtime.Http.Tests --no-restore -c Release -p:DSharpTestGroup=HttpFeatures --logger 'trx;LogFileName=http-features.trx' --results-directory /work/results
`;
    function container(stage, script, name) {
      const cid = join(config, `${name}-cid`);
      const args = ['run', '--rm', '--cidfile', cid, '--network=none', '--cap-drop=ALL', '--security-opt=no-new-privileges', '--pids-limit=256', '--memory=2g', '--cpus=2', '--read-only', '--user', `${uid}:${gid}`, '--tmpfs', '/tmp:rw,nosuid,nodev,size=512m'];
      for (const [source, destination, readonly] of [[stage, '/work', false], [join(config, 'passwd'), '/etc/passwd', true], [join(config, 'group'), '/etc/group', true], [join(config, 'nsswitch.conf'), '/etc/nsswitch.conf', true], [cache, '/packages', true]]) args.push('--mount', `type=bind,src=${source},dst=${destination}${readonly ? ',readonly' : ''}`);
      for (const key of ['HTTP_PROXY', 'HTTPS_PROXY', 'ALL_PROXY', 'http_proxy', 'https_proxy']) args.push('-e', `${key}=`);
      args.push(image, '/usr/bin/env', '-i', 'PATH=/usr/share/dotnet:/usr/bin:/bin', 'DOTNET_ROOT=/usr/share/dotnet', 'HOME=/tmp/home', 'DOTNET_CLI_HOME=/tmp/home', 'NUGET_PACKAGES=/packages', 'DOTNET_CLI_TELEMETRY_OPTOUT=1', 'DOTNET_PROCESSOR_COUNT=2', 'USER=verifier', 'LOGNAME=verifier', '/bin/bash', '-c', script);
      try { return spawnSync('docker', args, { stdio: 'inherit', timeout: 480000, killSignal: 'SIGKILL' }); }
      finally { if (existsSync(cid)) spawnSync('docker', ['rm', '-f', readFileSync(cid, 'utf8').trim()], { stdio: 'ignore', timeout: 30000 }); }
    }
    function collect(stage, name, key) {
      const path = join(stage, 'results', `${name}.trx`);
      safePath(path);
      assert(lstatSync(join(stage, 'results')).isDirectory(), 'Unsafe report directory');
      assert(!lstatSync(path).isSymbolicLink() && lstatSync(path).isFile() && lstatSync(path).size <= 512000, 'Unsafe/oversized report');
      copy(path, join(reports, `${name}.trx`));
      evidence[key] = compilerResults(join(reports, `${name}.trx`));
      evidence[key].suite = name;
      console.log(JSON.stringify(evidence[key]));
    }
    const baseline = container(baselineStage, baselineScript, 'baseline');
    const marker = join(baselineStage, 'build-status');
    if (existsSync(marker)) {
      safePath(marker);
      const status = lstatSync(marker);
      if (status.isFile() && status.size <= 64 && readFileSync(marker, 'utf8').trim() === 'success') evidence.build = 'success';
    }
    if (baseline.error) throw baseline.error;
    collect(baselineStage, 'http-baseline', 'baseline');
    assert(baseline.status === 0 && evidence.build === 'success' && evidence.baseline.total > 0, 'Offline HTTP baseline failed or incomplete');

    let priorCount = 0;
    if (selection.sourceChanged && selection.existingFeatureCount > 0) {
      const priorStage = join(config, 'prior-features'); mkdirSync(priorStage);
      const priorSelection = stageHttp(trusted, candidate, priorStage);
      for (const path of priorSelection.addedFeatures) unlinkSync(join(priorStage, path));
      const priorScript = featureScript.replace('http-features.trx', 'http-prior-features.trx');
      const prior = container(priorStage, priorScript, 'prior-features');
      if (prior.error) throw prior.error;
      collect(priorStage, 'http-prior-features', 'priorFeatures');
      assert(prior.status === 0, 'Offline prior HTTP feature tests failed');
      priorCount = evidence.priorFeatures.total;
    }

    // Capture and validate trusted baseline before candidate feature code runs.
    // Restage afresh so baseline execution cannot mutate the feature inputs.
    const featureStage = join(config, 'features'); mkdirSync(featureStage);
    stageHttp(trusted, candidate, featureStage);
    const feature = container(featureStage, featureScript, 'features');
    if (feature.error) throw feature.error;
    // Preserve a safely copied failing TRX before strict parsing rejects it.
    collect(featureStage, 'http-features', 'features');
    assert(feature.status === 0, 'Offline HTTP feature test failed');
    assert(evidence.baseline?.total > 0 && evidence.features?.total > 0, 'HTTP baseline and feature tests required');
    if (selection.sourceChanged) assertNewFeatureDiscovered(priorCount, evidence.features.total);
  } finally {
    if (config) rmSync(config, { recursive: true, force: true });
    writeFileSync(join(reports, 'http.json'), JSON.stringify(evidence));
  }
}

if (process.argv[1] && resolve(process.argv[1]) === fileURLToPath(import.meta.url)) main();
