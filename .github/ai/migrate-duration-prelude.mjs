// One-time migration of the exact reviewed Duration setup into the base harness.
import assert from 'node:assert/strict';
import { createHash } from 'node:crypto';
import { constants, closeSync, lstatSync, openSync, readFileSync, writeFileSync } from 'node:fs';
import { dirname, join, resolve } from 'node:path';
import { pathToFileURL } from 'node:url';

const base = '7ed5b4cbdc69de5ae8cbd984025060ca330806ae';
const hash = bytes => createHash('sha256').update(bytes).digest('hex');
function directory(path) {
  const value = resolve(path);
  for (let part = value; ; part = dirname(part)) {
    const stat = lstatSync(part);
    assert(stat.isDirectory() && !stat.isSymbolicLink(), 'Unsafe migration directory');
    if (dirname(part) === part) break;
  }
  return value;
}
function checked(root, parts, absent = false) {
  let path = directory(root);
  for (const part of parts.slice(0, -1)) {
    path = join(path, part);
    const stat = lstatSync(path);
    assert(stat.isDirectory() && !stat.isSymbolicLink(), 'Unsafe migration directory');
  }
  path = join(path, parts.at(-1));
  const stat = lstatSync(path, { throwIfNoEntry: false });
  if (absent) assert(!stat, 'Expected new trusted helper to be absent');
  else assert(stat && stat.isFile() && !stat.isSymbolicLink(), 'Unsafe migration input');
  return path;
}
export function migrateDurationPrelude(trusted, candidate, baseSha) {
  if (baseSha !== base) return false;
  assert.notEqual(directory(trusted), directory(candidate), 'Distinct trees required');
  const specs = [
    [['src', 'DSharp.Compiler', 'DSharp.Compiler.csproj'], '93ef596b47a53fb79edc34daef1cd6d744da7df2d6d07e3aa1b05c65b9199062', '12d85dbba86bd4edd240a83d7a790a93add80db21eefc211e5584233fbf13522'],
    [['.github', 'ai', 'verify-compiler.mjs'], 'eb17423950328e8de6b40ac38ffda07370444e2bb711353dd092c189ecf966d8', '4636c1b0890d8b703ba1a76511707bdbd6cfede2c894e70c796434450bc5844f'],
    [['.github', 'ai', 'duration-prelude-resource.mjs'], null, '7afbfe07e9d8ba2376707d2436d77c334495f83a9c0c842e8692ba5bbe518282'],
    [['.github', 'ai', 'tests', 'compiler-partition-migration.test.mjs'], '076d14d22516ab749a1609a367f59067f42d0770c4d529ee2b8b5502f633c210', 'b5e9788f0aff7331e74084bb92ee4ae443b38918ec1b44de71262db475491e1c']
  ];
  const source = ['src', 'DSharp.Compiler', 'Prelude', 'Duration.ds'];
  checked(trusted, source, true);
  checked(candidate, source);
  const changes = specs.map(([parts, oldHash, newHash]) => {
    const target = checked(trusted, parts, oldHash === null);
    const source = checked(candidate, parts);
    const before = oldHash === null ? null : readFileSync(target, 'utf8');
    const proposed = readFileSync(source, 'utf8');
    if (oldHash !== null) assert.equal(hash(before), oldHash, 'Unexpected trusted migration input');
    assert.equal(hash(proposed), newHash, 'Unexpected candidate migration input');
    return { target, before, proposed, fresh: oldHash === null };
  });
  const [project, verifier, , historicalTest] = changes;
  const resource = '    <EmbeddedResource Include="Prelude/Duration.ds" LogicalName="DSharp.Compiler.Prelude.Duration.ds" />\n';
  assert.equal(project.proposed.split(resource).length, 2, 'Expected exactly one Duration resource');
  assert.equal(project.proposed.replace(resource, ''), project.before, 'Unexpected project changes');
  const addition = "import { stageDurationPreludeResource } from './duration-prelude-resource.mjs';\n";
  const call = '  stageDurationPreludeResource(candidate, stage);\n';
  assert.equal(verifier.proposed.split(addition).length, 2, 'Expected exactly one helper import');
  assert.equal(verifier.proposed.split(call).length, 2, 'Expected exactly one helper call');
  assert.equal(verifier.proposed.replace(addition, '').replace(call, ''), verifier.before, 'Unexpected verifier changes');
  const projection = '// Reconstruct the exact pre-Duration verifier for this historical migration.\n' +
    'proposed[0]=proposed[0]\n' +
    ' .replace("import { stageDurationPreludeResource } from \'./duration-prelude-resource.mjs\';\\n",\'\')\n' +
    " .replace('  stageDurationPreludeResource(candidate, stage);\\n','');\n";
  assert.equal(historicalTest.proposed.split(projection).length, 2, 'Expected exactly one historical fixture projection');
  assert.equal(historicalTest.proposed.replace(projection, ''), historicalTest.before, 'Unexpected historical test changes');
  // Validate all inputs, destinations and projections before opening any output.
  for (const { target, proposed, fresh } of changes) {
    const flags = constants.O_WRONLY | constants.O_NOFOLLOW | (fresh ? constants.O_CREAT | constants.O_EXCL : constants.O_TRUNC);
    const fd = openSync(target, flags, 0o644);
    try { writeFileSync(fd, proposed); } finally { closeSync(fd); }
  }
  return true;
}
if (process.argv[1] && import.meta.url === pathToFileURL(process.argv[1]).href) {
  const [trusted, candidate, baseSha] = process.argv.slice(2);
  assert(trusted && candidate && baseSha, 'Expected trusted checkout, candidate checkout and base SHA');
  if (migrateDurationPrelude(trusted, candidate, baseSha))
    console.log('Applied the exact reviewed Duration staging migration.');
}
