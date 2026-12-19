import assert from 'node:assert/strict';
import { readdirSync, readFileSync, statSync } from 'node:fs';
import { join } from 'node:path';
import { after, test } from 'node:test';
import { close, render } from './testing/dom.ts';
import { load } from './testing/snapshots.ts';
import { kindNames, scenarioName } from './viewModel.ts';

after(close);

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

test('after Dispatch the pass says the scenario in the words of the choice on Fly', () => {
  for (const [name, kind] of [['starting-held-booking', 'airline'], ['vatsim-make-plan', 'simbrief'], ['starting-waits-sim', 'free']] as const) {
    const page = render(load(name));
    // On the ticket while Dispatch runs; on the flight page's pass after it.
    assert.ok(page.text('.fx-pass :is(.fx-flight__kind, .fx-tag)').startsWith(kind === 'free' ? 'No network' : kindNames[kind]), name);
    page.unmount();
  }
  const free = render(load('starting-waits-sim'));
  assert.doesNotMatch(free.text('.fx-pass'), /can.t tell|callsign|By SimBrief/i);
  free.unmount();
});
