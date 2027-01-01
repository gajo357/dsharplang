import assert from 'node:assert/strict';
import { compilerResults, descendants, readXml } from './validation.mjs';

const [firstPath, otherPath, mode, ...extra] = process.argv.slice(2);
assert(firstPath && otherPath && firstPath !== otherPath, 'Expected two distinct feature reports');
assert(!extra.length && (mode === undefined || mode === '--standalone'), 'Unexpected compiler partition mode');
const firstClass = mode === '--standalone' ? /DSharp\.Tests\.[A-L]/i : /DSharp\.Tests\.[A-M]/i;
const first = compilerResults(firstPath), other = compilerResults(otherPath);
const ns = 'http://microsoft.com/schemas/VisualStudio/TeamTest/2010';
function checkedResults(path, belongsInFirst) {
  const root = readXml(path), results = descendants(root, 'UnitTestResult', ns);
  const definitions = descendants(root, 'UnitTest', ns);
  const ids = definitions.map(definition => definition.attributes.id);
  assert(ids.length === results.length && ids.every(Boolean) && new Set(ids).size === ids.length,
    'Missing or duplicate feature definitions');
  const byId = new Map(definitions.map(definition => [definition.attributes.id, definition]));
  for (const result of results) {
    const definition = byId.get(result.attributes.testId);
    const methods = definition ? descendants(definition, 'TestMethod', ns) : [];
    assert.equal(methods.length, 1, 'Missing or ambiguous feature method');
    const name = methods[0].attributes.className;
    assert(typeof name === 'string' && name.length, 'Missing feature class');
    assert(typeof methods[0].attributes.name === 'string' && methods[0].attributes.name.length, 'Missing feature method name');
    assert.equal(firstClass.test(name), belongsInFirst, 'Feature result is in the wrong partition');
  }
  return results;
}
const firstResults = checkedResults(firstPath, true), otherResults = checkedResults(otherPath, false);
const ids = [...firstResults, ...otherResults].map(result => result.attributes.testId);
assert.equal(new Set(ids).size, ids.length, 'Duplicate feature results across partitions');
console.log(JSON.stringify({ suite: 'compiler', total: first.total + other.total,
  passed: first.passed + other.passed, skipped: 0, partitions: 2 }));
