import assert from 'node:assert/strict';
import { readdirSync, readFileSync, statSync } from 'node:fs';
import { join } from 'node:path';
import { test } from 'node:test';
import { scenarioName } from './viewModel.ts';

const root = new URL('../../../', import.meta.url);
function files(at: string, out: string[] = []): string[] {
  const here = new URL(at, root);
  for (const name of readdirSync(here)) {
    if (['node_modules', 'bin', 'obj', 'dist', 'archive', 'wwwroot'].includes(name)) continue;
    const path = join(at, name).replaceAll('\\', '/');
    if (statSync(new URL(path, root)).isDirectory()) files(path, out);
    else if (/\.(cs|tsx?|css|html|md|json)$/.test(name) && name !== 'scenarioNames.test.ts') out.push(path);
  }
  return out;
}

test('the pilot reads Free flight everywhere, never the old name', () => {
  const old = /Just fly/;
  const found = [...files('src'), ...files('design-system')].filter((f) => old.test(readFileSync(new URL(f, root), 'utf8')));
  assert.deepEqual(found, []);
  assert.equal(scenarioName('justFly'), 'Free flight');
});
