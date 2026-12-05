// Trusted orchestration: candidate code and its disposable PostgreSQL server run
// in separate network-disabled containers connected only by a private socket.
import assert from 'node:assert/strict';
import { randomBytes } from 'node:crypto';
import { chmodSync, copyFileSync, existsSync, lstatSync, mkdirSync, mkdtempSync, readFileSync, rmSync, unlinkSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { dirname, join, parse, relative, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';
import { spawnSync } from 'node:child_process';
import { compilerResults, descendants, files, readXml } from '../../scripts/validation.mjs';

const trusted = fileURLToPath(new URL('../..', import.meta.url));
const source = 'src/DSharp.Business.Postgres';
const baselineTests = 'tests/DSharp.Business.Postgres.Tests';
const featureTests = 'tests/postgres-business-features';
const ns = 'http://microsoft.com/schemas/VisualStudio/TeamTest/2010';

function safePath(path, allowMissing = false) {
  const absolute = resolve(path);
  let current = parse(absolute).root;
  for (const component of absolute.slice(current.length).split('/').filter(Boolean)) {
    current = join(current, component);
    let stat;
    try { stat = lstatSync(current); }
    catch (error) { if (allowMissing && error.code === 'ENOENT') return; throw error; }
    assert(!stat.isSymbolicLink(), `Unsafe symlink: ${current}`);
    if (current !== absolute) assert(stat.isDirectory(), `Unsafe ancestor: ${current}`);
  }
}
function copy(from, to) {
  safePath(from); assert(lstatSync(from).isFile(), `Unsafe source: ${from}`);
  safePath(to, true); mkdirSync(dirname(to), { recursive: true }); safePath(to, true);
  copyFileSync(from, to);
}
function checkedDirectory(root, path, required) {
  safePath(root); assert(lstatSync(root).isDirectory(), 'Unsafe root');
  let current = root;
  for (const component of path.split('/')) {
    current = join(current, component);
    let stat;
    try { stat = lstatSync(current); }
    catch (error) { if (error.code === 'ENOENT') { assert(!required, `Missing directory: ${current}`); return false; } throw error; }
    assert(stat.isDirectory() && !stat.isSymbolicLink(), `Unsafe directory: ${current}`);
  }
  return true;
}

// Base manifests and tests are immutable. Only optional .cs source and new
// feature files are overlaid; candidate scripts cannot replace trusted checks.
export function stagePostgresBusiness(trustedRoot, candidateRoot, stage) {
  for (const root of [trustedRoot, candidateRoot, stage]) {
    safePath(root); assert(lstatSync(root).isDirectory(), 'Unsafe stage root');
  }
  for (const name of ['global.json', 'Directory.Build.props', 'NuGet.Config']) {
    safePath(join(trustedRoot, name)); safePath(join(candidateRoot, name));
    assert(readFileSync(join(trustedRoot, name)).equals(readFileSync(join(candidateRoot, name))), `Trusted configuration modified: ${name}`);
    copy(join(trustedRoot, name), join(stage, name));
  }
  // These inputs are used by the trusted host harness rather than copied into
  // the test stage. Image/validation changes need their own reviewed migration.
  for (const name of ['package.json', 'package-lock.json', 'scripts/validation.mjs', '.github/ai/compiler-image.txt', '.github/ai/postgres-business-image.txt']) {
    safePath(join(trustedRoot, name)); safePath(join(candidateRoot, name));
    assert(readFileSync(join(trustedRoot, name)).equals(readFileSync(join(candidateRoot, name))), `Trusted verification input modified: ${name}`);
  }
  for (const path of [source, baselineTests]) {
    assert(checkedDirectory(trustedRoot, path, true)); assert(checkedDirectory(candidateRoot, path, true));
    const before = files(join(trustedRoot, path)); const after = files(join(candidateRoot, path));
    const editable = p => p.startsWith(source + '/') && p.endsWith('.cs');
    const immutable = before.map(p => relative(trustedRoot, p)).filter(p => !editable(p));
    const proposed = after.map(p => relative(candidateRoot, p)).filter(p => !editable(p));
    assert.deepEqual(proposed, immutable, 'Trusted PostgreSQL file set changed');
    for (const item of immutable) {
      assert(readFileSync(join(trustedRoot, item)).equals(readFileSync(join(candidateRoot, item))), `Trusted PostgreSQL file modified: ${item}`);
      copy(join(trustedRoot, item), join(stage, item));
    }
  }
  const before = files(join(trustedRoot, source)).filter(p => p.endsWith('.cs')).map(p => relative(trustedRoot, p));
  const after = files(join(candidateRoot, source)).filter(p => p.endsWith('.cs')).map(p => relative(candidateRoot, p));
  assert(after.length, 'No candidate PostgreSQL source');
  const sourceChanged = before.length !== after.length || before.some((p, i) => p !== after[i] || !readFileSync(join(trustedRoot, p)).equals(readFileSync(join(candidateRoot, p))));
  for (const path of after) copy(join(candidateRoot, path), join(stage, path));
  assert(checkedDirectory(candidateRoot, featureTests, true));
  const existing = checkedDirectory(trustedRoot, featureTests, false) ? files(join(trustedRoot, featureTests)).filter(p => p.endsWith('.cs')) : [];
  const candidate = files(join(candidateRoot, featureTests)).filter(p => p.endsWith('.cs'));
  assert(candidate.length, 'No PostgreSQL feature test source');
  const paths = new Set(candidate.map(p => relative(candidateRoot, p)));
  for (const item of existing) {
    const path = relative(trustedRoot, item);
    assert(paths.has(path), `Deleted trusted PostgreSQL feature: ${path}`);
    assert(readFileSync(item).equals(readFileSync(join(candidateRoot, path))), `Modified trusted PostgreSQL feature: ${path}`);
    copy(item, join(stage, path));
  }
  const old = new Set(existing.map(p => relative(trustedRoot, p)));
  const addedFeatures = candidate.map(p => relative(candidateRoot, p)).filter(p => !old.has(p));
  assert(!sourceChanged || addedFeatures.length > 0, 'PostgreSQL source changes require a new feature test');
  for (const path of addedFeatures) copy(join(candidateRoot, path), join(stage, path));
  return { sourceChanged, existingFeatureCount: existing.length, addedFeatures };
}

export function assertFeatureIdentities(prior, aggregate) {
  assert(Array.isArray(prior) && Array.isArray(aggregate), 'Expected test identities');
  const old = new Set(prior), all = new Set(aggregate);
  assert(old.size === prior.length && all.size === aggregate.length && aggregate.length > prior.length && aggregate.every(id => typeof id === 'string' && id.length) && prior.every(id => typeof id === 'string' && id.length && all.has(id)),
    'Changed source must preserve prior feature identities and add a discovered test');
}
function reportIdentities(path) {
  compilerResults(path);
  return descendants(readXml(path), 'UnitTestResult', ns).map(result => result.attributes.testId);
}
function command(commandName, args, options = {}) {
  const result = spawnSync(commandName, args, { encoding: 'utf8', timeout: 30000, ...options });
  if (result.error) throw result.error;
  assert.equal(result.status, 0, `${commandName} failed (${result.status ?? result.signal})`);
  return result.stdout;
}
function docker(args, options = {}) { return command('docker', args, options); }
export function removeContainer(cid, name, nonce) {
  // Reconcile even if `docker run` failed after creation but before writing its
  // cidfile. A random name alone is insufficient authority to remove a container.
  const check = spawnSync('docker', ['inspect', '--format', '{{.Id}}|{{index .Config.Labels "dsharp.setup.nonce"}}', name], { encoding: 'utf8', timeout: 30000 });
  if (check.error) throw check.error;
  if (check.status !== 0) {
    assert(/No such (object|container)/i.test(check.stderr), 'Container absence could not be verified');
    assert(!existsSync(cid), 'Container name disappeared after cidfile creation');
    return;
  }
  const [id, label] = check.stdout.trim().split('|');
  assert(/^[a-f0-9]{64}$/.test(id) && label === nonce, 'Container ownership could not be verified');
  if (existsSync(cid)) { safePath(cid); assert.equal(readFileSync(cid, 'utf8').trim(), id, 'Container id changed'); }
  docker(['rm', '-f', id]);
  const after = spawnSync('docker', ['inspect', id], { encoding: 'utf8', timeout: 30000 });
  if (after.error) throw after.error;
  assert(after.status !== 0 && /No such (object|container)/i.test(after.stderr), 'Container cleanup could not be verified');
}
export function assertContainerIsolation(info, user, socket, readonly, memory, cpus, pids) {
  const host = info.HostConfig, config = info.Config, network = info.NetworkSettings;
  assert(host && config && network, 'Missing container inspection evidence');
  assert.equal(host.NetworkMode, 'none', 'Container network is enabled');
  assert.equal(host.ReadonlyRootfs, true, 'Container root is writable');
  assert.equal(config.User, user, 'Container user differs');
  assert(Array.isArray(config.Env), 'Missing container environment evidence');
  for (const entry of config.Env) {
    if (/^(?:https?_proxy|all_proxy|no_proxy)=/i.test(entry)) assert(entry.endsWith('='), 'Proxy credentials or routing leaked into container');
  }
  assert.equal(host.Privileged, false, 'Privileged container is forbidden');
  assert.deepEqual(host.CapDrop, ['ALL'], 'Container capabilities were not dropped');
  assert(!host.CapAdd?.length, 'Added capabilities are forbidden');
  assert(host.SecurityOpt?.includes('no-new-privileges'), 'No-new-privileges is required');
  assert.equal(host.Memory, memory, 'Unexpected container memory bound');
  assert.equal(host.NanoCpus, cpus, 'Unexpected container CPU bound');
  assert.equal(host.PidsLimit, pids, 'Unexpected container process bound');
  assert.notEqual(host.PidMode, 'host'); assert.notEqual(host.IpcMode, 'host');
  assert.equal(Object.keys(host.PortBindings || {}).length, 0, 'Published ports are forbidden');
  assert(network.Ports && typeof network.Ports === 'object' && !Array.isArray(network.Ports), 'Missing container port evidence');
  assert.equal(Object.keys(network.Ports).length, 0, 'Container ports are exposed');
  const mounts = info.Mounts || [];
  assert(!mounts.some(m => /(?:^|\/)docker\.sock$/.test(m.Source || '')), 'Docker control socket is forbidden');
  const sockets = mounts.filter(m => m.Destination === '/socket');
  assert.equal(sockets.length, 1, 'Exactly one private socket mount is required');
  assert.equal(sockets[0].Type, 'bind'); assert.equal(sockets[0].Source, socket);
  assert.equal(sockets[0].RW, !readonly, 'Socket mount permissions differ');
}
function inspectContainer(cid, user, socket, readonly, memory, cpus, pids) {
  safePath(cid); const id = readFileSync(cid, 'utf8').trim(); assert(/^[a-f0-9]{64}$/.test(id));
  const info = JSON.parse(docker(['inspect', '--format', '{{json .}}', id]));
  assertContainerIsolation(info, user, socket, readonly, memory, cpus, pids);
  return id;
}
export function waitForServer(server, invoke = spawnSync, pause = () => Atomics.wait(new Int32Array(new SharedArrayBuffer(4)), 0, 0, 1000), now = Date.now) {
  const deadline = now() + 60000;
  for (let i = 0; i < 60 && now() < deadline; i++) {
    const logs = invoke('docker', ['logs', server], { encoding: 'utf8', timeout: 10000 });
    if (logs.error) throw logs.error;
    assert.equal(logs.status, 0, 'PostgreSQL server stopped before initialization');
    if ((logs.stdout + logs.stderr).includes('PostgreSQL init process complete; ready for start up.')) {
      const check = invoke('docker', ['exec', server, 'pg_isready', '-h', '/socket', '-U', 'postgres', '-d', 'postgres'], { encoding: 'utf8', timeout: 10000 });
      if (check.error) throw check.error;
      if (check.status === 0) return;
    }
    pause();
  }
  throw new Error('PostgreSQL server was not ready in time');
}

function main() {
  assert(process.argv.length === 4, 'Usage: verify-postgres-business.mjs <candidateRoot> <reports>');
  const candidate = resolve(process.argv[2]), reports = resolve(process.argv[3]);
  safePath(candidate); assert(lstatSync(candidate).isDirectory(), 'Unsafe candidate root');
  safePath(reports, true); mkdirSync(reports, { recursive: true }); safePath(reports);
  assert(lstatSync(reports).isDirectory(), 'Unsafe reports directory');
  for (const name of ['postgres-business-baseline.trx', 'postgres-business-prior-features.trx', 'postgres-business-features.trx', 'postgres-business.json']) {
    try { unlinkSync(join(reports, name)); } catch (error) { if (error.code !== 'ENOENT') throw error; }
  }
  const evidence = { attempted: true, build: 'failure' };
  let config, cleanupFailed = false;
  try {
    const cache = resolve(process.env.AI_NUGET_CACHE || join(dirname(reports), 'dsharp-nuget-cache'));
    safePath(cache, true); mkdirSync(cache, { recursive: true }); safePath(cache);
    const keys = ['PATH', 'HOME', 'DOTNET_ROOT', 'DOTNET_CLI_HOME', 'XDG_RUNTIME_DIR', 'HTTP_PROXY', 'HTTPS_PROXY', 'NO_PROXY', 'http_proxy', 'https_proxy', 'no_proxy', 'SSL_CERT_FILE'];
    const env = Object.fromEntries(keys.filter(k => process.env[k] !== undefined).map(k => [k, process.env[k]]));
    Object.assign(env, { NUGET_PACKAGES: cache, DOTNET_CLI_TELEMETRY_OPTOUT: '1' });
    command('dotnet', ['restore', join(trusted, baselineTests, 'DSharp.Business.Postgres.Tests.csproj'), '--locked-mode', '--packages', cache], { cwd: trusted, env, stdio: 'inherit', timeout: 240000 });
    config = mkdtempSync(join(tmpdir(), 'dsharp-pg-business-'));
    const firstStage = join(config, 'baseline'); mkdirSync(firstStage);
    const selection = stagePostgresBusiness(trusted, candidate, firstStage);
    const uid = process.getuid(), gid = process.getgid(); assert(uid > 0, 'Verifier requires a non-root host user');
    writeFileSync(join(config, 'passwd'), `root:x:0:0:root:/root:/bin/bash\nverifier:x:${uid}:${gid}:verifier:/tmp/home:/bin/bash\n`);
    writeFileSync(join(config, 'group'), `root:x:0:\nverifier:x:${gid}:\n`);
    writeFileSync(join(config, 'nsswitch.conf'), 'passwd: files\ngroup: files\nhosts: files dns\n');
    for (const path of ['.github/ai/compiler-image.txt', '.github/ai/postgres-business-image.txt']) { safePath(join(trusted, path)); assert(lstatSync(join(trusted, path)).isFile()); }
    const sdkImage = readFileSync(join(trusted, '.github/ai/compiler-image.txt'), 'utf8').trim();
    const pgImage = readFileSync(join(trusted, '.github/ai/postgres-business-image.txt'), 'utf8').trim();
    assert(/^mcr\.microsoft\.com\/dotnet\/sdk@sha256:[0-9a-f]{64}$/.test(sdkImage), 'Unpinned SDK image');
    assert(/^postgres@sha256:[0-9a-f]{64}$/.test(pgImage), 'Unpinned PostgreSQL image');
    assert.equal(process.platform, 'linux', 'PostgreSQL test image requires Linux');
    assert.equal(process.arch, 'x64', 'PostgreSQL test image requires amd64');
    // Pull before creating any container; no untrusted code has started.
    docker(['pull', sdkImage], { stdio: 'inherit', timeout: 240000 });
    docker(['pull', pgImage], { stdio: 'inherit', timeout: 240000 });
    assert.equal(docker(['image', 'inspect', '--format', '{{.Os}}/{{.Architecture}}', pgImage]).trim(), 'linux/amd64', 'Unexpected PostgreSQL image architecture');
    const baselineScript = `set -euo pipefail\ncd /work\ntest "$(dotnet --version)" = 11.0.100\ndotnet restore tests/DSharp.Business.Postgres.Tests/DSharp.Business.Postgres.Tests.csproj --locked-mode --packages /packages --source /packages -p:NuGetAudit=false\ndotnet build tests/DSharp.Business.Postgres.Tests/DSharp.Business.Postgres.Tests.csproj --no-restore -c Release\necho success > build-status\ndotnet test tests/DSharp.Business.Postgres.Tests --no-build --no-restore -c Release --logger 'trx;LogFileName=postgres-business-baseline.trx' --results-directory /work/results\n`;
    const featureScript = `set -euo pipefail\ncd /work\ntest "$(dotnet --version)" = 11.0.100\ndotnet restore tests/DSharp.Business.Postgres.Tests/DSharp.Business.Postgres.Tests.csproj --locked-mode --packages /packages --source /packages -p:NuGetAudit=false\ndotnet test tests/DSharp.Business.Postgres.Tests --no-restore -c Release -p:DSharpTestGroup=PostgresBusinessFeatures --logger 'trx;LogFileName=postgres-business-features.trx' --results-directory /work/results\n`;
    function container(stage, script, name) {
      const socket = join(config, `${name}-socket`), serverCid = join(config, `${name}-server-cid`), clientCid = join(config, `${name}-client-cid`);
      mkdirSync(socket); chmodSync(socket, 0o777); // Its parent is a private mkdtemp directory; client mount is read-only.
      const adminPassword = randomBytes(24).toString('hex'), testPassword = randomBytes(24).toString('hex');
      const nonce = randomBytes(24).toString('hex');
      const serverName = `dsharp-pg-server-${randomBytes(16).toString('hex')}`;
      const clientName = `dsharp-pg-client-${randomBytes(16).toString('hex')}`;
      try {
        docker(['run', '-d', '--pull=never', '--name', serverName, '--label', `dsharp.setup.nonce=${nonce}`, '--cidfile', serverCid, '--network=none', '--read-only', '--cap-drop=ALL', '--security-opt=no-new-privileges', '--user', '999:999', '--pids-limit=128', '--memory=512m', '--cpus=1', '--tmpfs', '/tmp:rw,nosuid,nodev,size=64m', '--tmpfs', '/var/run/postgresql:rw,nosuid,nodev,uid=999,gid=999,size=16m', '--tmpfs', '/var/lib/postgresql/data:rw,nosuid,nodev,uid=999,gid=999,mode=700,size=256m', '--mount', `type=bind,src=${socket},dst=/socket`, '-e', 'HTTP_PROXY=', '-e', 'HTTPS_PROXY=', '-e', 'ALL_PROXY=', '-e', 'http_proxy=', '-e', 'https_proxy=', '-e', 'all_proxy=', '-e', 'NO_PROXY=', '-e', 'no_proxy=', '-e', `POSTGRES_PASSWORD=${adminPassword}`, '-e', 'POSTGRES_INITDB_ARGS=--auth-local=scram-sha-256', pgImage, '-c', 'listen_addresses=', '-c', 'unix_socket_directories=/socket,/var/run/postgresql', '-c', 'unix_socket_permissions=0770']);
        const server = inspectContainer(serverCid, '999:999', socket, false, 536870912, 1000000000, 128);
        waitForServer(server);
        // A separate unprivileged role owns only this disposable test database.
        docker(['exec', '-e', `PGPASSWORD=${adminPassword}`, server, 'psql', '-h', '/var/run/postgresql', '-U', 'postgres', '-d', 'postgres', '-v', 'ON_ERROR_STOP=1', '-c', `CREATE ROLE dsharp_probe LOGIN PASSWORD '${testPassword}'`, '-c', 'CREATE DATABASE dsharp_probe OWNER dsharp_probe']);
        const connection = `Host=/socket;Database=dsharp_probe;Username=dsharp_probe;Password=${testPassword};Maximum Pool Size=4`;
        const args = ['run', '--pull=never', '--name', clientName, '--label', `dsharp.setup.nonce=${nonce}`, '--cidfile', clientCid, '--network=none', '--cap-drop=ALL', '--security-opt=no-new-privileges', '--pids-limit=256', '--memory=2g', '--cpus=2', '--read-only', '--user', `${uid}:${gid}`, '--group-add', '999', '--tmpfs', '/tmp:rw,nosuid,nodev,size=512m'];
        for (const [from, to, readonly] of [[stage, '/work', false], [socket, '/socket', true], [join(config, 'passwd'), '/etc/passwd', true], [join(config, 'group'), '/etc/group', true], [join(config, 'nsswitch.conf'), '/etc/nsswitch.conf', true], [cache, '/packages', true]]) args.push('--mount', `type=bind,src=${from},dst=${to}${readonly ? ',readonly' : ''}`);
        for (const key of ['HTTP_PROXY', 'HTTPS_PROXY', 'ALL_PROXY', 'NO_PROXY', 'http_proxy', 'https_proxy', 'all_proxy', 'no_proxy']) args.push('-e', `${key}=`);
        args.push(sdkImage, '/usr/bin/env', '-i', 'PATH=/usr/share/dotnet:/usr/bin:/bin', 'DOTNET_ROOT=/usr/share/dotnet', 'HOME=/tmp/home', 'DOTNET_CLI_HOME=/tmp/home', 'NUGET_PACKAGES=/packages', 'DOTNET_CLI_TELEMETRY_OPTOUT=1', 'DOTNET_PROCESSOR_COUNT=2', 'USER=verifier', 'LOGNAME=verifier', `DSHARP_POSTGRES_TEST_CONNECTION=${connection}`, '/bin/bash', '-c', script);
        const result = spawnSync('docker', args, { stdio: 'inherit', timeout: 480000, killSignal: 'SIGKILL' });
        if (result.error) throw result.error;
        inspectContainer(clientCid, `${uid}:${gid}`, socket, true, 2147483648, 2000000000, 256);
        return result;
      } finally {
        let failure;
        for (const [cid, name] of [[clientCid, clientName], [serverCid, serverName]]) {
          try { removeContainer(cid, name, nonce); } catch (error) { failure ||= error; }
        }
        if (failure) { cleanupFailed = true; throw failure; }
      }
    }
    function collect(stage, name, key) {
      const path = join(stage, 'results', `${name}.trx`); safePath(path);
      assert(lstatSync(join(stage, 'results')).isDirectory(), 'Unsafe report directory');
      assert(!lstatSync(path).isSymbolicLink() && lstatSync(path).isFile() && lstatSync(path).size <= 512000, 'Unsafe/oversized report');
      copy(path, join(reports, `${name}.trx`));
      evidence[key] = compilerResults(join(reports, `${name}.trx`)); evidence[key].suite = name;
      console.log(JSON.stringify(evidence[key]));
    }
    const baseline = container(firstStage, baselineScript, 'baseline');
    const marker = join(firstStage, 'build-status');
    if (existsSync(marker)) { safePath(marker); const status = lstatSync(marker); if (status.isFile() && status.size <= 64 && readFileSync(marker, 'utf8').trim() === 'success') evidence.build = 'success'; }
    collect(firstStage, 'postgres-business-baseline', 'baseline');
    assert(baseline.status === 0 && evidence.build === 'success' && evidence.baseline.total > 0, 'PostgreSQL baseline failed or incomplete');
    let prior = [];
    if (selection.sourceChanged && selection.existingFeatureCount > 0) {
      const stage = join(config, 'prior'); mkdirSync(stage); const staged = stagePostgresBusiness(trusted, candidate, stage);
      for (const path of staged.addedFeatures) unlinkSync(join(stage, path));
      const result = container(stage, featureScript.replace('postgres-business-features.trx', 'postgres-business-prior-features.trx'), 'prior');
      collect(stage, 'postgres-business-prior-features', 'priorFeatures');
      assert.equal(result.status, 0, 'Prior PostgreSQL features failed');
      prior = reportIdentities(join(reports, 'postgres-business-prior-features.trx'));
    }
    const featureStage = join(config, 'features'); mkdirSync(featureStage); stagePostgresBusiness(trusted, candidate, featureStage);
    const feature = container(featureStage, featureScript, 'features');
    collect(featureStage, 'postgres-business-features', 'features');
    assert.equal(feature.status, 0, 'PostgreSQL features failed');
    assert(evidence.baseline?.total > 0 && evidence.features?.total > 0, 'Both PostgreSQL suites are required');
    if (selection.sourceChanged) assertFeatureIdentities(prior, reportIdentities(join(reports, 'postgres-business-features.trx')));
  } finally {
    if (config && !cleanupFailed) rmSync(config, { recursive: true, force: true });
    writeFileSync(join(reports, 'postgres-business.json'), JSON.stringify(evidence));
  }
}
if (process.argv[1] && resolve(process.argv[1]) === fileURLToPath(import.meta.url)) main();
