// The page draws every tool from what the core says of it: as text, with a link only to the plugin's own hosts, and with plain tiles
// while the core has said nothing.
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { test } from 'node:test';
import type { PluginCatalogue } from './state.ts';
import { catalogue, wholeCatalogue } from './testing/plugins.ts';
import * as tools from './tools.ts';
import { hasPlan, isAirline, isOnline, networkOf, scenarioName, scenarioTable } from './viewModel.ts';

test('until the core has said it an ask is at a plain tile, not at one of wayPoint\'s own', () => {
  tools.learn(null);
  for (const scenario of ['vamsysVatsim', null]) {
    const tile = tools.toolOf(tools.toolOfAsk('startPegasus', scenario));
    assert.deepEqual([tile.name, tile.icon], ['An app', 'unknown']);
  }
  tools.learn(wholeCatalogue());
  assert.deepEqual(['startPegasus', 'startRest', 'example'].map((ask) => tools.toolOf(tools.toolOfAsk(ask, 'vamsysVatsim')).name), ['vAMSYS Pegasus', 'wayPoint', 'An app']);
});

/** A way of another wayPoint: each of the shipped ones with a network, flown on Example Net. */
function invented(): PluginCatalogue {
  const said = wholeCatalogue();
  said.plugins.push({ ...said.plugins.find((p) => p.id === 'vatsim')!, id: 'example-net', name: 'Example Net' });
  said.page!.about.push({ id: 'example-net', role: 'network' });
  const ways = said.page!.scenarios.filter((s) => s.network).map((s) => ({ ...s, id: `${s.id}-example`, network: 'example-net' }));
  said.page!.scenarios.push(...ways);
  return said;
}

test('a way is named by who flies it and on what', () => {
  tools.learn(invented());
  const said = invented();
  said.page!.scenarios.push(
    { id: 'planner-offline', tools: [], planner: 'simbrief', asks: {} }, { id: 'airline-offline', tools: [], airline: 'example-net', asks: {} }, { id: 'nothing', tools: [], asks: {} });
  tools.learn(said);
  assert.deepEqual(['vamsysVatsim-example', 'simbriefVatsim-example', 'planner-offline', 'airline-offline', 'nothing', 'gone'].map(scenarioName),
    ['vAMSYS online on Example Net', 'SimBrief and Example Net', 'SimBrief offline', 'Example Net offline', 'Free flight', 'A scenario this page does not know']);
  assert.deepEqual([isOnline('nothing'), hasPlan('nothing'), isAirline('airline-offline'), hasPlan('airline-offline')], [false, false, true, false]);
  // The five the page brings have the names they always had, and the same come out of the catalogue.
  for (const s of scenarioTable) {
    said.page!.scenarios.push({ ...said.page!.scenarios.find((w) => w.id === s.id)!, id: `as-${s.id}` });
    tools.learn(said);
    assert.deepEqual([scenarioName(`as-${s.id}`), isOnline(`as-${s.id}`), hasPlan(`as-${s.id}`), isAirline(`as-${s.id}`)], [scenarioName(s.id), s.online, s.hasPlan, s.airline]);
  }
  assert.deepEqual([networkOf('vamsysVatsim-example'), networkOf('vamsysVatsim'), networkOf('gone'), networkOf(null)], ['Example Net', 'VATSIM', 'the network', 'VATSIM']);
  // Before the catalogue is there, wayPoint's own flights are told as ever: nothing flickers.
  tools.learn(null);
  assert.deepEqual(scenarioTable.map((s) => scenarioName(s.id)), ['vAMSYS online on VATSIM', 'vAMSYS offline', 'SimBrief and VATSIM', 'SimBrief offline', 'Free flight']);
  assert.deepEqual([networkOf('simbriefVatsim'), networkOf(undefined), networkOf('vamsysVatsim-example')], ['VATSIM', 'VATSIM', 'the network']);
  tools.learn(wholeCatalogue());
});

test('no table of the page names a plugin any more', () => {
  const ids = catalogue().plugins.map((p) => p.id);
  assert.ok(ids.length > 8);
  for (const f of ['tools.ts', 'findHelp.ts', 'asks.ts', 'useCatalogue.ts', 'barModel.ts', 'pages/flows/FlowsPage.tsx', 'stage/accounts.ts', 'ui/base/AppIcon.tsx', 'stage/starting.ts', 'stage/flows.ts']) {
    const code = readFileSync(new URL(f, import.meta.url), 'utf8').replace(/\/\*[\s\S]*?\*\//g, '').replace(/^\s*\/\/.*$/gm, '');
    for (const id of ids) {
      const times = code.match(new RegExp(`['"]${id.replace(/[.*+?^${}()|[\]\\]/g, '\\$&')}['"]`, 'g'))?.length ?? 0;
      assert.equal(times, 0, `${f}: ${id}`);
    }
  }
});
