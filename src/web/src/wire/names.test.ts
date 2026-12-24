// The names of products in the new pages' sentences: from the catalogue, or a plain word, and nothing is asked for them.
import assert from 'node:assert/strict';
import { afterEach, beforeEach, test } from 'node:test';
import type { PluginCatalogue } from '../state.ts';
import { wholeCatalogue } from '../testing/plugins.ts';
import { file, imports } from '../testing/wire.ts';
import { learn, type Role } from '../tools.ts';
import { calledFor, calledOf, nameOf, plain, say } from './names.ts';

const roles = Object.keys(plain) as Role[];
const shipped = wholeCatalogue();
const idOf = (role: Role) => shipped.page!.about.find((a) => a.role === role)?.id;
/** Without the plugin of one role, as if it had never been there. */
const lacking = (role: Role): PluginCatalogue => {
  const id = idOf(role);
  return {
    plugins: shipped.plugins.filter((p) => p.id !== id),
    page: { ...shipped.page!, about: shipped.page!.about.filter((a) => a.id !== id), tiles: shipped.page!.tiles.filter((t) => t.id !== id) },
  };
};

const realFetch = globalThis.fetch;
let asked = 0;
beforeEach(() => {
  asked = 0;
  globalThis.fetch = (async () => { asked++; throw new Error('asked'); }) as typeof fetch;
});
afterEach(() => {
  globalThis.fetch = realFetch;
  assert.equal(asked, 0, 'no name asks for anything');
  learn(wholeCatalogue());
});

const told = () => Object.fromEntries(roles.map((r) => [r, calledFor(r)]));
/** Nothing in a sentence is an id, an empty place or a word of the program. */
const clean = (text: string) => assert.ok(text.trim() !== '' && !/undefined|null|\{|\}/.test(text), text);

test('risk 10: before the catalogue, and with an empty one, every job has its plain word', () => {
  const empty: PluginCatalogue = { plugins: [], page: { about: [], tiles: [], scenarios: [], asks: {} } as never };
  for (const catalogue of [null, empty]) {
    learn(catalogue);
    assert.deepEqual(told(), plain);
    for (const role of roles) {
      const id = idOf(role);
      clean(say(`Signed out of {${role}}.`));
      if (id) for (const word of [nameOf(id), calledOf(id)]) assert.notEqual(word, id);
    }
    assert.equal(say('{network} has no plan. Look at {network}.'), 'The network has no plan. Look at the network.');
  }
});

test('risk 10: where one plugin is missing the plain word stands for that one only', () => {
  learn(wholeCatalogue());
  const all = told();
  for (const role of ['airline', 'planner', 'network', 'client', 'tracker'] as Role[]) {
    learn(wholeCatalogue());
    assert.ok(idOf(role), `${role} is in the shipped catalogue`);
    assert.notEqual(all[role], plain[role]);
    learn(lacking(role));
    assert.deepEqual(told(), { ...all, [role]: plain[role] }, role);
    const said = say('{airline}, {planner}, {network}, {client}, {tracker}');
    clean(said);
    for (const other of ['airline', 'planner', 'network', 'client', 'tracker'] as Role[]) assert.ok(said.toLowerCase().includes((other === role ? plain[other] : all[other]).toLowerCase()), `${other} without ${role}`);
  }
});

test('an id nobody knows is never said, and a job the page has no word for stays to be seen', () => {
  learn(wholeCatalogue());
  assert.equal(nameOf('example-thing'), 'an app');
  assert.equal(calledOf('example-thing'), 'an app');
  assert.equal(say('At {nobody}.'), 'At {nobody}.');
});

test('risk 13: names.ts reads the catalogue the page holds and nothing else', () => {
  assert.deepEqual(imports(file('src/web/src/wire/names.ts')).map((i) => i.from), ['../tools.ts']);
  assert.deepEqual(imports(file('src/web/src/tools.ts')).filter((i) => !i.type).map((i) => i.from), ['react']);
});
