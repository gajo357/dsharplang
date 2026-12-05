import test from 'node:test';
import assert from 'node:assert/strict';
import { chmodSync, cpSync, existsSync, mkdirSync, mkdtempSync, readFileSync, rmSync, symlinkSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { fileURLToPath } from 'node:url';
import { spawnSync } from 'node:child_process';
import { assertContainerIsolation, assertFeatureIdentities, removeContainer, stagePostgresBusiness, waitForServer } from '../verify-postgres-business.mjs';

const repository = fileURLToPath(new URL('../../..', import.meta.url));
function fixture() {
  const root = mkdtempSync(join(tmpdir(), 'pg-business-stage-test-'));
  const trusted = join(root, 'trusted'), candidate = join(root, 'candidate'), stage = join(root, 'stage');
  for (const dir of [trusted, candidate, stage]) mkdirSync(dir);
  for (const path of ['global.json', 'Directory.Build.props', 'NuGet.Config', 'package.json', 'package-lock.json', 'scripts/validation.mjs', '.github/ai/compiler-image.txt', '.github/ai/postgres-business-image.txt', 'src/DSharp.Business.Postgres', 'tests/DSharp.Business.Postgres.Tests', 'tests/postgres-business-features']) {
    for (const target of [trusted, candidate]) cpSync(join(repository, path), join(target, path), { recursive: true, filter: p => !/(?:^|\/)(?:bin|obj)$/.test(p) });
  }
  return {root, trusted, candidate, stage};
}
test('PostgreSQL staging requires a new feature and preserves prior identities', () => {
  const f = fixture();
  try {
    const source = 'src/DSharp.Business.Postgres/PostgresSetupProbe.cs';
    writeFileSync(join(f.candidate, source), readFileSync(join(f.candidate, source), 'utf8') + '\n// changed\n');
    assert.throws(() => stagePostgresBusiness(f.trusted, f.candidate, f.stage), /new feature/);
    writeFileSync(join(f.candidate, 'tests/postgres-business-features/New.cs'), 'class New {}');
    const result = stagePostgresBusiness(f.trusted, f.candidate, f.stage);
    assert.equal(result.sourceChanged, true); assert.equal(result.addedFeatures.length, 1);
    assert.throws(() => assertFeatureIdentities(['old'], ['new', 'other']), /preserve prior/);
    assert.throws(() => assertFeatureIdentities(['old'], ['old', 'old']), /preserve prior/);
    assert.doesNotThrow(() => assertFeatureIdentities(['old'], ['old', 'new']));
  } finally { rmSync(f.root, {recursive:true, force:true}); }
});
test('PostgreSQL staging rejects altered trusted files, deleted tests and symlinks', () => {
  for (const mutation of ['config', 'manifest', 'lock', 'baseline', 'feature', 'symlink', 'extra', 'validator', 'image', 'package']) {
    const f = fixture();
    try {
      const path = { config:'global.json', manifest:'src/DSharp.Business.Postgres/DSharp.Business.Postgres.csproj', lock:'src/DSharp.Business.Postgres/packages.lock.json', baseline:'tests/DSharp.Business.Postgres.Tests/PostgresSetupTests.cs', feature:'tests/postgres-business-features/PostgresConstraintTests.cs', symlink:'tests/postgres-business-features/PostgresConstraintTests.cs', extra:'tests/DSharp.Business.Postgres.Tests/Unexpected.cs', validator:'scripts/validation.mjs', image:'.github/ai/postgres-business-image.txt', package:'package-lock.json' }[mutation];
      if (mutation === 'symlink') { rmSync(join(f.candidate, path)); symlinkSync('/tmp', join(f.candidate, path)); }
      else if (mutation === 'feature') rmSync(join(f.candidate, path));
      else writeFileSync(join(f.candidate, path), 'tampered');
      assert.throws(() => stagePostgresBusiness(f.trusted, f.candidate, f.stage), undefined, mutation);
    } finally { rmSync(f.root, {recursive:true, force:true}); }
  }
});
test('PostgreSQL container inspection rejects network, privilege and mount regressions', () => {
  const valid = () => ({
    HostConfig: { NetworkMode:'none', ReadonlyRootfs:true, Privileged:false, CapDrop:['ALL'], CapAdd:null,
      SecurityOpt:['no-new-privileges'], Memory:1024, NanoCpus:1000, PidsLimit:8, PidMode:'', IpcMode:'private', PortBindings:{} },
    Config: { User:'1000:1000', Env:['HTTP_PROXY='] }, NetworkSettings: { Ports:{} },
    Mounts: [{ Type:'bind', Source:'/safe/socket', Destination:'/socket', RW:false }]
  });
  const check = value => assertContainerIsolation(value, '1000:1000', '/safe/socket', true, 1024, 1000, 8);
  assert.doesNotThrow(() => check(valid()));
  for (const mutate of [
    x => x.HostConfig.NetworkMode = 'bridge', x => x.HostConfig.ReadonlyRootfs = false,
    x => x.HostConfig.Privileged = true, x => x.HostConfig.CapDrop = [],
    x => x.HostConfig.CapAdd = ['SYS_ADMIN'], x => x.HostConfig.SecurityOpt = [],
    x => x.HostConfig.PidsLimit = 0, x => x.HostConfig.Memory = 0,
    x => x.HostConfig.NanoCpus = 0, x => x.HostConfig.PidMode = 'host',
    x => x.HostConfig.PortBindings = {'5432/tcp':[{}]}, x => x.NetworkSettings.Ports = {'5432/tcp':[{}]}, x => delete x.NetworkSettings.Ports,
    x => x.Config.User = '0:0', x => x.Config.Env = ['HTTP_PROXY=http://unsafe'], x => x.Mounts[0].RW = true,
    x => x.Mounts.push({Source:'/var/run/docker.sock',Destination:'/other',RW:false})
  ]) { const info = valid(); mutate(info); assert.throws(() => check(info)); }
});
test('PostgreSQL readiness rejects server failure and a bounded timeout', () => {
  const failure = () => ({status:1, stdout:'', stderr:'stopped'});
  assert.throws(() => waitForServer('id', failure, () => {}), /stopped/);
  let attempts = 0;
  const pending = () => { attempts++; return {status:0, stdout:'starting', stderr:''}; };
  assert.throws(() => waitForServer('id', pending, () => {}), /not ready in time/);
  assert.equal(attempts, 60);
  const ready = (_command, args) => args[0] === 'logs'
    ? {status:0, stdout:'PostgreSQL init process complete; ready for start up.', stderr:''}
    : {status:0, stdout:'accepting connections', stderr:''};
  assert.doesNotThrow(() => waitForServer('id', ready, () => {}));
});
test('PostgreSQL cleanup removes only its labelled container and fails closed', () => {
  const root = mkdtempSync(join(tmpdir(), 'pg-business-cleanup-test-'));
  const bin = join(root, 'bin'); mkdirSync(bin);
  const docker = join(bin, 'docker'), cid = join(root, 'cid'), log = join(root, 'log');
  const oldPath = process.env.PATH, oldMode = process.env.PG_CLEANUP_MODE, oldLog = process.env.PG_CLEANUP_LOG;
  const id = 'a'.repeat(64), nonce = 'nonce';
  try {
    writeFileSync(docker, `#!/bin/sh\nprintf '%s\\n' "$*" >> "$PG_CLEANUP_LOG"\nif [ "$1" = rm ]; then exit 0; fi\nif [ "$1" = inspect ] && [ "$2" = --format ]; then\n  case "$PG_CLEANUP_MODE" in absent) echo 'No such object' >&2; exit 1;; down) echo 'daemon unavailable' >&2; exit 1;; wrong) echo '${id}|wrong';; *) echo '${id}|nonce';; esac\n  exit 0\nfi\necho 'No such object' >&2\nexit 1\n`);
    chmodSync(docker, 0o755); process.env.PATH = `${bin}:${oldPath}`; process.env.PG_CLEANUP_LOG = log;
    writeFileSync(cid, id); process.env.PG_CLEANUP_MODE = 'good';
    assert.doesNotThrow(() => removeContainer(cid, 'owned-name', nonce));
    assert.match(readFileSync(log, 'utf8'), new RegExp(`rm -f ${id}`));
    writeFileSync(log, ''); process.env.PG_CLEANUP_MODE = 'wrong';
    assert.throws(() => removeContainer(cid, 'owned-name', nonce), /ownership/);
    assert.doesNotMatch(readFileSync(log, 'utf8'), /rm -f/);
    process.env.PG_CLEANUP_MODE = 'down';
    assert.throws(() => removeContainer(cid, 'owned-name', nonce), /absence/);
    process.env.PG_CLEANUP_MODE = 'absent';
    assert.throws(() => removeContainer(cid, 'owned-name', nonce), /disappeared/);
    rmSync(cid); assert.doesNotThrow(() => removeContainer(cid, 'owned-name', nonce));
  } finally {
    process.env.PATH = oldPath;
    if (oldMode === undefined) delete process.env.PG_CLEANUP_MODE; else process.env.PG_CLEANUP_MODE = oldMode;
    if (oldLog === undefined) delete process.env.PG_CLEANUP_LOG; else process.env.PG_CLEANUP_LOG = oldLog;
    rmSync(root, {recursive:true, force:true});
  }
});
test('PostgreSQL CI bootstrap is restricted to the exact absent setup base', () => {
  const workflow = readFileSync(join(repository, '.github/workflows/ci.yml'), 'utf8');
  const begin = workflow.indexOf('      - name: Verify PostgreSQL business candidate with the base harness\n');
  const end = workflow.indexOf('      - name: Verify PostgreSQL business with the proposed harness\n', begin);
  assert(begin >= 0 && end > begin, 'Expected base verification step');
  const step = workflow.slice(begin, end), marker = '        run: |\n';
  assert(step.includes(marker));
  const script = step.slice(step.indexOf(marker) + marker.length).split('\n').map(line => line.startsWith('          ') ? line.slice(10) : line).join('\n');
  const base = '3518cf38c77fa03b6965954d217def28a761ef3a';
  const root = mkdtempSync(join(tmpdir(), 'pg-bootstrap-test-'));
  const bin = join(root, 'bin'), trusted = join(root, 'trusted'), candidate = join(root, 'candidate'), log = join(root, 'node.log');
  try {
    for (const path of [bin, trusted, candidate, join(trusted,'src'), join(trusted,'tests'), join(trusted,'scripts'), join(trusted,'.github/ai/tests'), join(candidate,'scripts'), join(candidate,'.github/ai')]) mkdirSync(path, {recursive:true});
    for (const path of ['global.json','Directory.Build.props','NuGet.Config','package.json','package-lock.json','scripts/validation.mjs','.github/ai/compiler-image.txt']) {
      writeFileSync(join(trusted,path), 'trusted'); writeFileSync(join(candidate,path), 'trusted');
    }
    writeFileSync(join(bin,'git'), '#!/bin/sh\nprintf "%s\\n" "$MOCK_GIT_SHA"\n');
    writeFileSync(join(bin,'node'), '#!/bin/sh\nprintf "%s\\n" "$*" >> "$MOCK_NODE_LOG"\n');
    chmodSync(join(bin,'git'),0o755); chmodSync(join(bin,'node'),0o755);
    const run = (sha, gitSha = sha) => spawnSync('bash', ['-c', script], {cwd:root, encoding:'utf8', env:{...process.env, PATH:`${bin}:${process.env.PATH}`, BASE_SHA:sha, MOCK_GIT_SHA:gitSha, MOCK_NODE_LOG:log, GITHUB_WORKSPACE:root, RUNNER_TEMP:root}});
    assert.equal(run(base).status, 0, 'exact absent setup base should bootstrap');
    assert.notEqual(run('0'.repeat(40)).status, 0, 'different base must fail closed');
    assert.notEqual(run(base, '0'.repeat(40)).status, 0, 'mismatched checked-out base must fail');
    writeFileSync(join(candidate,'scripts/validation.mjs'), 'modified');
    assert.notEqual(run(base).status, 0, 'modified shared validation must fail');
    writeFileSync(join(candidate,'scripts/validation.mjs'), 'trusted');
    const partial = join(trusted, 'src/DSharp.Business.Postgres'); mkdirSync(partial);
    assert.notEqual(run(base).status, 0, 'partial base setup must fail'); rmSync(partial, {recursive:true});
    const src = join(trusted, 'src'); rmSync(src, {recursive:true}); symlinkSync(root, src);
    assert.notEqual(run(base).status, 0, 'symlinked ancestor must fail'); rmSync(src); mkdirSync(src);
    const verifier = join(trusted, '.github/ai/verify-postgres-business.mjs'); writeFileSync(verifier, 'trusted');
    const image = join(trusted, '.github/ai/postgres-business-image.txt'); writeFileSync(image, 'trusted');
    assert.equal(run('0'.repeat(40)).status, 0, 'existing base verifier must run');
    assert.match(readFileSync(log,'utf8'), /trusted\/\.github\/ai\/verify-postgres-business\.mjs/);
    rmSync(src, {recursive:true}); symlinkSync(root, src);
    assert.notEqual(run('0'.repeat(40)).status, 0, 'existing verifier must not bypass unsafe ancestor');
    rmSync(src); mkdirSync(src);
    const validator = join(trusted, 'scripts/validation.mjs'); rmSync(validator); symlinkSync('/tmp', validator);
    assert.notEqual(run('0'.repeat(40)).status, 0, 'existing verifier must reject symlinked shared validation');
    rmSync(validator); writeFileSync(validator, 'trusted'); rmSync(image);
    rmSync(verifier); symlinkSync('/tmp', verifier);
    assert.notEqual(run(base).status, 0, 'symlinked base verifier must fail');
  } finally { rmSync(root, {recursive:true, force:true}); }
});
test('PostgreSQL CI preparation executes only trusted bootstrap and pinned npm inputs', () => {
  const workflow = readFileSync(join(repository, '.github/workflows/ci.yml'), 'utf8');
  const job = workflow.slice(workflow.indexOf('  postgres-business-verification:\n'));
  assert(!job.includes('global-json-file: candidate/global.json'), 'Candidate SDK must not be installed before trust checks');
  const begin = job.indexOf('      - name: Prepare PostgreSQL business verifier dependencies\n');
  const end = job.indexOf('      - name: Verify PostgreSQL business candidate with the base harness\n', begin);
  assert(begin >= 0 && end > begin, 'Expected preparation step');
  const step = job.slice(begin, end), marker = '        run: |\n';
  const script = step.slice(step.indexOf(marker) + marker.length).split('\n').map(line => line.startsWith('          ') ? line.slice(10) : line).join('\n');
  const root = mkdtempSync(join(tmpdir(), 'pg-prepare-test-'));
  const trusted = join(root,'trusted'), candidate = join(root,'candidate'), bin = join(root,'bin');
  try {
    for (const path of [join(trusted,'.github/ai'),join(candidate,'.github/ai'),bin]) mkdirSync(path,{recursive:true});
    for (const path of ['global.json','package.json','package-lock.json']) {
      writeFileSync(join(trusted,path),'same'); writeFileSync(join(candidate,path),'same');
    }
    writeFileSync(join(trusted,'.github/ai/bootstrap.sh'), '#!/bin/sh\nprintf trusted > trusted-called\n');
    writeFileSync(join(candidate,'.github/ai/bootstrap.sh'), '#!/bin/sh\nprintf candidate > candidate-called\n');
    writeFileSync(join(bin,'npm'), '#!/bin/sh\nprintf "%s\\n" "$*" > npm-called\n'); chmodSync(join(bin,'npm'),0o755);
    const run = () => spawnSync('bash',['-c',script],{cwd:root,encoding:'utf8',env:{...process.env,PATH:`${bin}:${process.env.PATH}`}});
    let result=run(); assert.equal(result.status,0,result.stderr); assert.equal(readFileSync(join(root,'trusted-called'),'utf8'),'trusted');
    assert(!existsSync(join(root,'candidate-called')), 'Candidate bootstrap was executed');
    assert.match(readFileSync(join(root,'npm-called'),'utf8'), /ci --prefix candidate --ignore-scripts/);
    writeFileSync(join(candidate,'package-lock.json'),'changed'); assert.notEqual(run().status,0); writeFileSync(join(candidate,'package-lock.json'),'same');
    for (const name of ['.npmrc','npm-shrinkwrap.json','node_modules']) {
      writeFileSync(join(candidate,name),'unexpected'); assert.notEqual(run().status,0, `${name} must fail closed`); rmSync(join(candidate,name));
    }
    rmSync(join(candidate,'.github/ai'),{recursive:true}); symlinkSync('/tmp',join(candidate,'.github/ai'));
    assert.notEqual(run().status,0,'symlinked candidate ancestor must fail closed');
  } finally { rmSync(root,{recursive:true,force:true}); }
});
