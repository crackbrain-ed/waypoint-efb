// The sentences that move to the new pages, letter for letter: with the shipped catalogue each reads as today's page has it. The copy
// inventory (A5) is not there yet, so this begins with what the maps themselves say. Each page task adds the sentences it moves.
import assert from 'node:assert/strict';
import { test } from 'node:test';
import { wholeCatalogue } from '../testing/plugins.ts';
import { learn } from '../tools.ts';
import { UNTIL_TOLD } from '../oldNames.ts';
import { netWords } from '../stage/net.ts';
import { calledFor, say } from './names.ts';
import { values } from './values/index.ts';

/** The sentence as a new file has it, and as it reads today. */
const moved: [now: string, today: string][] = [
  // The sign beside the callsign while the network can't be read. It is new with this release: the drawing has it so.
  ['{network}?', 'VATSIM?'],
  // The other words of the online state (stage/net.ts), as the drawing has them.
  ['On {network}', 'On VATSIM'], ['{network} lost', 'VATSIM lost'],
];

test('risk 13: every moved sentence reads as today under the shipped catalogue', () => {
  learn(wholeCatalogue());
  for (const [now, today] of moved) assert.equal(say(now), today);
});

test('the jobs of the shipped catalogue have the names of today', () => {
  learn(wholeCatalogue());
  assert.deepEqual({ airline: calledFor('airline'), planner: calledFor('planner'), network: calledFor('network'), client: calledFor('client') }, UNTIL_TOLD);
});

/** Every text of the maps that has a place for a name. */
const open = (value: unknown): string[] => (typeof value === 'string' ? (/\{\w+\}/.test(value) ? [value] : [])
  : value && typeof value === 'object' ? Object.values(value).flatMap(open) : []);

test('every sentence of the maps with a name in it is on the list', () => {
  const said = [...new Set([...open(values), ...open(netWords)])];
  assert.ok(said.length > 0);
  assert.deepEqual(said.filter((s) => !moved.some(([now]) => now === s)), []);
});
