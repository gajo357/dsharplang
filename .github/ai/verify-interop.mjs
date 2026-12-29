// Stage the approved local fixture. Candidate C# executes only in the feature container.
import assert from 'node:assert/strict';
import { spawnSync } from 'node:child_process';
import { createHash } from 'node:crypto';
import { copyFileSync, lstatSync, mkdirSync, mkdtempSync, readFileSync, readdirSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { dirname, join, parse, resolve } from 'node:path';
import { fileURLToPath, pathToFileURL } from 'node:url';

const project = 'tests/DSharp.Interop.Tests/DSharp.Interop.Tests.csproj';
const fixture = 'tests/interop-fixtures';
const features = 'tests/interop-features';
const bootstrapBase = '084e9a15647e28d9deb86e1790bbdd4816fe7471';
const bootstrapFiles = new Map([
  ['tests/interop-fixtures/ManagedProbe/ManagedProbe.csproj', 'f3784fcb14a9f31144dfc8dfb4fefcffc38d66a7f5ec65fb7eb6e312021db96a'],
  ['tests/interop-fixtures/ManagedProbe/Operations.cs', 'ab1be5166418c9879805764853cd9e4fe65e959e2f830e6fe750f1ba9710909e'],
  ['tests/interop-fixtures/ManagedProbe/packages.lock.json', 'b3c5e4a8ca8e8e9b867124355fd997226d6a45ef7924fb06460bf389050392c5'],
  ['tests/interop-fixtures/ManagedProbe/expected.sha256', '397ca822f15a39b78478c552cc236d88a4b9f590c7bdae6c752c3e13b91f5bd3'],
  ['tests/interop-fixtures/Consumer/Consumer.csproj', '5e57ae26d044b0db1017b9f1de622976eded4f4b9558b3511cf4ec51b6ed7ef2'],
  ['tests/interop-fixtures/Consumer/Program.cs', '620a2fb37d9010ce7780bf768ed856dcd3fdaa30a16a436342a28973d5d0bd46'],
  ['tests/interop-fixtures/Consumer/packages.lock.json', '89c6e4939a65bb99dbf574c864c83fa5c5bc42121fe9e8f99820ac236771f9ea'],
  ['tests/interop-fixtures/Inspector/Inspector.csproj', 'b21d73dc46eee0e37c9b7239ff8096ff68d58d85d7799db90336f9f85901be52'],
  ['tests/interop-fixtures/Inspector/Program.cs', '4a7d2baff37b5c21244572240f1171f3272d4de5a35f87d7e60ac6679a541661'],
  ['tests/interop-fixtures/Inspector/packages.lock.json', 'b3c5e4a8ca8e8e9b867124355fd997226d6a45ef7924fb06460bf389050392c5'],
  ['tests/DSharp.Interop.Tests/DSharp.Interop.Tests.csproj', 'cf053e851e5955444811aefac142bb802fbce684e88291de0994b80e6a85ea96'],
  ['tests/DSharp.Interop.Tests/packages.lock.json', '6008278275f25ffee8eccee889c214e8a46850e49ffe706c433a7f5868749d14'],
  ['tests/DSharp.Interop.Tests/SetupTests.cs', '4dce302a1bb1ce0fd8ec5480e1270e4f97ac011adc45aa49c27af295b20bc0bc'],
  ['.github/ai/interop-pilot.mjs', '6f556ec895c368adc6e2abb0141d3f7f69fa87da8c453445831d29b9e1aa3f00'],
  ['scripts/verify-interop.sh', '86c9aefeb1b2742e2855dc12ff04105946cb49745b56f03ea5e4047bf340516b'],
]);
const reportsLimit = 512000;
const packageName = 'DSharp.ManagedProbe.1.0.0.nupkg';
const imagePath = '.github/ai/compiler-image.txt';
const paths = [
  'global.json', 'Directory.Build.props', 'NuGet.Config', imagePath,
  ...['ManagedProbe/ManagedProbe.csproj', 'ManagedProbe/Operations.cs',
    'ManagedProbe/packages.lock.json', 'ManagedProbe/expected.sha256', 'Consumer/Consumer.csproj',
    'Consumer/Program.cs', 'Consumer/packages.lock.json', 'Inspector/Inspector.csproj',
    'Inspector/Program.cs', 'Inspector/packages.lock.json'].map(name => `${fixture}/${name}`),
  project, 'tests/DSharp.Interop.Tests/packages.lock.json', 'tests/DSharp.Interop.Tests/SetupTests.cs',
];

function checked(path, kind, optional = false) {
  const absolute = resolve(path);
  const root = parse(absolute).root;
  const parts = absolute.slice(root.length).split('/').filter(Boolean);
  let current = root;
  for (const [index, part] of parts.entries()) {
    current = join(current, part);
    let stat;
    try { stat = lstatSync(current); }
    catch (error) {
      if (optional && error.code === 'ENOENT') return false;
      throw error;
    }
    const directory = index < parts.length - 1 || kind === 'directory';
    assert(directory ? stat.isDirectory() : stat.isFile(), `Unsafe ${kind} path: ${current}`);
  }
  return true;
}

function copy(source, destination) {
  checked(source, 'file');
  checked(destination, 'file', true);
  mkdirSync(dirname(destination), { recursive: true });
  copyFileSync(source, destination);
}

function testFiles(root, relative = features) {
  const path = join(root, relative);
  if (!checked(path, 'directory', true)) return [];
  assert(relative.split('/').length <= 8, 'Interop feature nesting is too deep');
  const paths = [];
  const entries = readdirSync(path, { withFileTypes: true });
  assert(entries.length <= 128, 'Too many interop feature inputs');
  for (const entry of entries) {
    const next = join(relative, entry.name);
    if (entry.isDirectory()) paths.push(...testFiles(root, next));
    else {
      assert(entry.isFile() && entry.name.endsWith('.cs'), `Unexpected feature input: ${next}`);
      assert(lstatSync(join(root, next)).size <= 65536, `Oversized interop feature input: ${next}`);
      paths.push(next);
    }
    assert(paths.length <= 128, 'Too many interop feature inputs');
  }
  return paths.sort();
}

export function bootstrapInterop(trusted, candidate, base) {
  assert.equal(base, bootstrapBase, 'Missing merged interop verifier on an unapproved base');
  checked(trusted, 'directory');
  checked(candidate, 'directory');
  for (const [path, digest] of bootstrapFiles) {
    const input = join(candidate, path);
    checked(input, 'file');
    assert(!checked(join(trusted, path), 'file', true), `Bootstrap cannot replace a trusted file: ${path}`);
    assert.equal(createHash('sha256').update(readFileSync(input)).digest('hex'), digest,
      `Bootstrap input differs from its reviewed digest: ${path}`);
  }
  for (const path of bootstrapFiles.keys()) copy(join(candidate, path), join(trusted, path));
  copy(fileURLToPath(import.meta.url), join(trusted, '.github/ai/verify-interop.mjs'));
}

export function stageInterop(trusted, candidate, destination, includeFeatures = true) {
  for (const root of [trusted, candidate, destination]) checked(root, 'directory');
  for (const path of paths) {
    const original = join(trusted, path);
    const proposed = join(candidate, path);
    checked(original, 'file');
    checked(proposed, 'file');
    assert(readFileSync(original).equals(readFileSync(proposed)), `Changed trusted input: ${path}`);
    copy(original, join(destination, path));
  }

  const prior = testFiles(trusted);
  const current = testFiles(candidate);
  for (const path of prior) {
    assert(current.includes(path), `Deleted trusted interop feature: ${path}`);
    assert(readFileSync(join(trusted, path)).equals(readFileSync(join(candidate, path))),
      `Changed trusted interop feature: ${path}`);
  }
  assert(current.length > 0, 'No interop feature tests');
  if (includeFeatures) {
    for (const path of current) {
      copy(join(prior.includes(path) ? trusted : candidate, path), join(destination, path));
    }
  }
}

export function reviewedDigest(root) {
  const path = join(root, fixture, 'ManagedProbe/expected.sha256');
  checked(path, 'file');
  assert(lstatSync(path).size === 65, 'Invalid fixture digest size');
  const digest = readFileSync(path, 'utf8');
  assert(/^[0-9a-f]{64}\n$/.test(digest), 'Invalid fixture digest');
  return digest.trim();
}

export async function validationFrom(trusted) {
  const path = join(trusted, 'scripts/validation.mjs');
  checked(path, 'file');
  return import(pathToFileURL(path).href);
}

const prepareFixture = `set -euo pipefail
cd /work
test "\$(dotnet --version)" = 11.0.100
mkdir -p /tmp/home /tmp/empty /work/evidence
fixture=tests/interop-fixtures
inspector="\$fixture/Inspector/Inspector.csproj"
dotnet restore "\$inspector" --locked-mode --source /tmp/empty --packages /tmp/inspector-cache -p:NuGetAudit=false
dotnet build "\$inspector" --no-restore -c Release -o /work/evidence/inspector
inspect=/work/evidence/inspector/Inspector.dll
cp "\$fixture/ManagedProbe/expected.sha256" evidence/
for attempt in 1 2; do
  mkdir -p "/tmp/probe-\$attempt" "/tmp/pack-\$attempt"
  cp "\$fixture/ManagedProbe/"* "/tmp/probe-\$attempt/"
  cp global.json Directory.Build.props "/tmp/probe-\$attempt/"
  project="/tmp/probe-\$attempt/ManagedProbe.csproj"
  dotnet restore "\$project" --locked-mode --source /tmp/empty --packages "/tmp/probe-cache-\$attempt" -p:NuGetAudit=false
  dotnet pack "\$project" --no-restore -c Release -o "/tmp/pack-\$attempt"
  dotnet "\$inspect" normalize "/tmp/pack-\$attempt/${packageName}" "/tmp/pack-\$attempt/normalized.nupkg"
  dotnet "\$inspect" inspect "/tmp/pack-\$attempt/normalized.nupkg" evidence/expected.sha256 | tee -a evidence/hashes
done
cmp /tmp/pack-1/normalized.nupkg /tmp/pack-2/normalized.nupkg
cp /tmp/pack-1/normalized.nupkg evidence/${packageName}
dotnet "\$inspect" inspect /work/evidence/${packageName} evidence/expected.sha256
for attempt in 1 2; do
  cp -r "\$fixture/Consumer" "/tmp/consumer-\$attempt"
  cp global.json Directory.Build.props "/tmp/consumer-\$attempt/"
  project="/tmp/consumer-\$attempt/Consumer.csproj"
  dotnet restore "\$project" --locked-mode --source /work/evidence --packages "/tmp/consumer-cache-\$attempt" -p:NuGetAudit=false
  dotnet build "\$project" --no-restore -c Release
  dotnet "/tmp/consumer-\$attempt/bin/Release/net11.0/Consumer.dll" | tee -a evidence/outputs
  cp "/tmp/consumer-\$attempt/packages.lock.json" "evidence/lock-\$attempt.json"
done
test "\$(cat evidence/outputs)" = "\$(printf '42\\n42\\n')"
`;

function testScript(suite, group) {
  return `set -euo pipefail
cd /work
test "\$(dotnet --version)" = 11.0.100
dotnet restore ${project} --locked-mode --packages /packages --source /packages -p:NuGetAudit=false
dotnet test ${project} --no-restore -c Release -p:DSharpTestGroup=${group} --logger 'trx;LogFileName=${suite}.trx' --results-directory /work/results
`;
}

function container(config, stage, cache, image, name, script, evidence) {
  const uid = process.getuid();
  const gid = process.getgid();
  assert(uid > 0, 'Interop verification requires a non-root host user');
  const cid = join(config, `${name}-cid`);
  const args = ['run', '--rm', '--cidfile', cid, '--network=none', '--cap-drop=ALL',
    '--security-opt=no-new-privileges', '--pids-limit=256', '--memory=2g', '--cpus=2',
    '--read-only', '--user', `${uid}:${gid}`, '--tmpfs', '/tmp:rw,nosuid,nodev,size=512m'];
  const mounts = [[stage, '/work', false], [cache, '/packages', true],
    [join(config, 'passwd'), '/etc/passwd', true], [join(config, 'group'), '/etc/group', true],
    [join(config, 'nsswitch.conf'), '/etc/nsswitch.conf', true]];
  if (evidence) mounts.push([evidence, '/evidence', true]);
  for (const [source, destination, readonly] of mounts)
    args.push('--mount', `type=bind,src=${source},dst=${destination}${readonly ? ',readonly' : ''}`);
  args.push(image, '/usr/bin/env', '-i', 'PATH=/usr/share/dotnet:/usr/bin:/bin',
    'DOTNET_ROOT=/usr/share/dotnet', 'HOME=/tmp/home', 'DOTNET_CLI_HOME=/tmp/home',
    'DOTNET_CLI_TELEMETRY_OPTOUT=1', 'DOTNET_PROCESSOR_COUNT=2', 'NUGET_PACKAGES=/packages',
    'DSHARP_INTEROP_EVIDENCE=/evidence', '/bin/bash', '-c', script);
  try {
    const result = spawnSync('docker', args, { stdio: 'inherit', timeout: 360000, killSignal: 'SIGKILL' });
    if (result.error) throw result.error;
    return result.status;
  } finally {
    if (checked(cid, 'file', true))
      spawnSync('docker', ['rm', '-f', readFileSync(cid, 'utf8').trim()], { stdio: 'ignore', timeout: 30000 });
  }
}

export async function verifyInterop(trusted, candidate, reports, cache) {
  const { compilerResults } = await validationFrom(trusted);
  checked(reports, 'directory', true);
  mkdirSync(reports, { recursive: true });
  checked(cache, 'directory');
  for (const name of ['interop-baseline.trx', 'interop-features.trx', 'interop.json']) {
    const path = join(reports, name);
    if (checked(path, 'file', true)) rmSync(path);
  }
  checked(join(trusted, imagePath), 'file');
  const image = readFileSync(join(trusted, imagePath), 'utf8').trim();
  assert(/^mcr\.microsoft\.com\/dotnet\/sdk@sha256:[a-f0-9]{64}$/.test(image), 'Unpinned SDK image');
  const digest = reviewedDigest(trusted);
  const config = mkdtempSync(join(tmpdir(), 'dsharp-interop-'));
  try {
    const uid = process.getuid();
    const gid = process.getgid();
    writeFileSync(join(config, 'passwd'), `root:x:0:0:root:/root:/bin/bash\nverifier:x:${uid}:${gid}:verifier:/tmp/home:/bin/bash\n`);
    writeFileSync(join(config, 'group'), `root:x:0:\nverifier:x:${gid}:\n`);
    writeFileSync(join(config, 'nsswitch.conf'), 'passwd: files\ngroup: files\nhosts: files\n');
    const baseline = join(config, 'baseline');
    const featureStage = join(config, 'feature');
    mkdirSync(baseline);
    mkdirSync(featureStage);
    stageInterop(trusted, candidate, baseline, false);
    stageInterop(trusted, candidate, featureStage);

    assert.equal(container(config, baseline, cache, image, 'fixture', prepareFixture), 0,
      'Offline fixture preparation failed');
    const evidence = join(baseline, 'evidence');
    checked(evidence, 'directory');
    for (const name of ['hashes', 'outputs']) checked(join(evidence, name), 'file');
    assert.equal(readFileSync(join(evidence, 'hashes'), 'utf8'), `${digest}\n${digest}\n`);
    assert.equal(readFileSync(join(evidence, 'outputs'), 'utf8'), '42\n42\n');

    function collect(stage, suite, status) {
      const name = `${suite}.trx`;
      const file = join(stage, 'results', name);
      checked(file, 'file');
      assert(lstatSync(file).size <= reportsLimit, 'Oversized interop report');
      const report = join(reports, name);
      copy(file, report);
      const result = { ...compilerResults(report), suite };
      assert.equal(status, 0, `${suite} did not complete`);
      console.log(JSON.stringify(result));
      return result;
    }

    const baselineSuite = 'interop-baseline';
    const baselineReport = collect(baseline, baselineSuite,
      container(config, baseline, cache, image, 'baseline', testScript(baselineSuite, 'Baseline')));
    const featureSuite = 'interop-features';
    const featureReport = collect(featureStage, featureSuite,
      container(config, featureStage, cache, image, 'features', testScript(featureSuite, 'InteropFeatures'), evidence));
    const summary = { fixtureSha256: digest, lockedRestores: 2, result: 42, baseline: baselineReport, features: featureReport };
    const summaryPath = join(reports, 'interop.json');
    checked(summaryPath, 'file', true);
    writeFileSync(summaryPath, JSON.stringify(summary, null, 2));
    console.log(JSON.stringify(summary));
  } finally {
    rmSync(config, { recursive: true, force: true });
  }
}

if (process.argv[1] && resolve(process.argv[1]) === fileURLToPath(import.meta.url)) {
  assert.equal(process.argv.length, 6, 'Use <trusted> <candidate> <reports> <cache> or bootstrap <trusted> <candidate> <base>');
  if (process.argv[2] === 'bootstrap') bootstrapInterop(...process.argv.slice(3));
  else await verifyInterop(...process.argv.slice(2).map(value => resolve(value)));
}
