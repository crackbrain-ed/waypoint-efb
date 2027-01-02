// What stage/flows.ts makes of the core's answers: the names in its sentences (section 9.2 of the plan), the order's notes and the odd cases.
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { after, test } from 'node:test';
import { close, source } from '../testing/dom.ts';
import type { AppRow } from '../state.ts';
import { change, flowsCatalogue, flowsSetup, flowsViews, plugOff, versions } from '../testing/flowsViews.ts';
import { wholeCatalogue } from '../testing/plugins.ts';
import { pressesIn, sameTwice } from '../testing/onceInAView.ts';
import { load, loadSetup } from '../testing/snapshots.ts';
import type { ScenarioId } from '../viewModel.ts';
import type { Flow, FlowTold } from './flows.ts';

after(close);
const { ADMINISTRATORS, flowFor, flowHead, flowOf, lineAt, openFlight, savedOf } = await source('/src/stage/flows.ts') as typeof import('./flows.ts');
const { bookSays } = await source('/src/stage/first.ts') as typeof import('./first.ts');
const { pluginGroups } = await source('/src/stage/plugins.ts') as typeof import('./plugins.ts');
const { learn } = await source('/src/tools.ts') as typeof import('../tools.ts');
const told = (more: Partial<FlowTold> = {}): FlowTold => ({ s: load('start-empty'), view: flowsSetup(), catalogue: flowsCatalogue(), lost: false, place: 'pc', tablet: false, scenario: 'vamsysVatsim', open: new Set(), ...more });
const flow = (more: Partial<FlowTold> = {}) => { const t = told(more); learn(t.catalogue); return flowOf(t); };
const step = (f: Flow, id: string) => f.steps.find((s) => s.id === id)!;
const app = (f: Flow, id: string) => step(f, 'start').apps!.find((a) => a.id === id)!;
/** Every text of the flow and its head, and no id or press. */
const words = (of: unknown, key = ''): string[] => (typeof of === 'string' ? (['id', 'icon', 'press', 'key', 'plugin', 'kind', 'value', 'wire', 'tone', 'url', 'does'].includes(key) && !/ /.test(of) ? [] : [of])
  : Array.isArray(of) ? of.flatMap((one) => words(one, key)) : of && typeof of === 'object' ? Object.entries(of).flatMap(([k, v]) => words(v, k)) : []);
const PRODUCTS = /vAMSYS|SimBrief|VATSIM|vPilot|Pegasus|Flightradar24|Active Sky|GSX/;

test('risk 7: with other names the sentences have those, and none of the shipped ones', () => {
  for (const scenario of ['vamsysVatsim', 'simbriefVatsim', 'justFly'] as ScenarioId[]) {
    const all = [...words(flow({ scenario })), ...words(flowHead(scenario))];
    for (const one of all) assert.doesNotMatch(one, PRODUCTS);
  }
  const f = flow();
  assert.deepEqual([step(f, 'book').by, step(f, 'plan').by, step(f, 'file').by, step(f, 'connect').by], ['Example Air', 'Example Plans', 'ExNet', 'Example Client']);
  assert.equal(step(f, 'connect').says[0], 'wayPoint connects Example Client on stand, once your flight plan is on ExNet. It waits a few seconds, so you can stop it.');
});

test('"Disconnect after parking" has the six choices of the plugin, a line that is true for each, and nothing to press while the connection is off', () => {
  const row = (change: (t: FlowTold) => void) => { const t = told(); change(t); learn(t.catalogue); return step(flowOf(t), 'connect').rows.find((r) => r.label === 'Disconnect after parking')!; };
  const chosen = (value: string, more: object = {}) => row((t) => Object.assign(t.catalogue.plugins.find((p) => p.id === 'chat')!.settings![0], { value, ...more })), minutes = 'Parked with engines off. A warning comes 2 minutes before.';
  const control = chosen('after10').control as { value: string; options: { text: string }[] };
  assert.deepEqual([control.value, control.options.map((o) => o.text)], ['after10', ['At the stand', '5 min', '10 min', '15 min', '30 min', 'Never']]);
  assert.deepEqual(['atStand', 'after5', 'after10', 'after15', 'after30', 'never'].map((value) => { const one = chosen(value); return (one.control as { value: string }).value === value && one.note; }), ['Parked with engines off. You have 10 s to stop it.', minutes, minutes, minutes, minutes, 'wayPoint disconnects only when you press.']);
  const off = row((t) => { t.view.vPilot.on = false; });
  assert.deepEqual([off.note, off.still], ['Needs "Connect to the network".', true]);
  const device = chosen('after5', { canChange: false });
  assert.deepEqual([device.state, device.control, device.elsewhere], ['5 min', undefined, 'Changed on the PC only.']);
  // Plugins only leads here.
  const all = JSON.stringify(pluginGroups({ s: load('start-empty'), view: flowsSetup(), catalogue: wholeCatalogue(), lost: false, place: 'pc', stale: false, open: new Set(['plugin-vpilot']) } as never));
  assert.ok(all.includes('Connect vPilot for me') && !all.includes('Disconnect after parking'), all.slice(0, 400));
});

test('risk 7: without a catalogue, with an empty one and with one plugin missing the plain word stands there', () => {
  const empty = { ...flowsCatalogue(), plugins: [] }, bare = flowsSetup();
  empty.page = { ...empty.page!, about: [], tiles: [], scenarios: [] };
  // The core has no line of a plugin it does not have.
  for (const lines of Object.values(bare.flows!)) lines.splice(0, lines.length, ...lines.filter((l) => l.group || l.id === 'msfs2024'));
  for (const known of [null, empty]) {
    learn(known);
    const f = flowOf(told({ view: bare, catalogue: empty }));
    for (const one of words(f)) assert.doesNotMatch(one, /\{|undefined|null/);
    for (const s of f.steps.filter((s) => s.id !== 'start')) assert.match(s.by, /^\S.*, no plugin$/, s.id);
  }
  const c = flowsCatalogue();
  c.plugins = c.plugins.filter((p) => p.id !== 'live');
  c.page!.about = c.page!.about.filter((a) => a.id !== 'live');
  const f = flow({ catalogue: c });
  assert.match(step(f, 'file').by, /no plugin$/);
  assert.equal(step(f, 'book').by, 'Example Air', 'the others keep their names');
  for (const one of [...words(f), ...words(flowHead('vamsysVatsim'))]) assert.doesNotMatch(one, /ExNet|\{|undefined/);
});

test('risk 7: a name of markup is text, a long name of the network gives way to a word, and the shipped names read as today', () => {
  const c = flowsCatalogue();
  c.plugins.find((p) => p.id === 'site')!.name = '<img src=x onerror=alert(1)>';
  c.plugins.find((p) => p.id === 'live')!.name = 'Example Network of the World';
  const f = flow({ catalogue: c });
  assert.equal(step(f, 'book').by, '<img src=x onerror=alert(1)>');
  assert.equal(flowHead('vamsysVatsim').nets![0].text, 'Online');
  const view = loadSetup('apps'), shipped = flow({ view, catalogue: wholeCatalogue() });
  assert.deepEqual([flowHead('vamsysVatsim').ways.map((w) => w.text), flowHead('vamsysVatsim').nets!.map((n) => n.text)], [['vAMSYS', 'SimBrief', 'Free flight'], ['VATSIM', 'Offline']]);
  assert.deepEqual(shipped.steps.map((s) => s.id), ['book', 'plan', 'file', 'start', 'connect', 'report']);
});

test('the choice of the head keeps the network over a free flight', () => {
  assert.deepEqual(flowFor('vamsysVatsim', { way: 'free' }), { picked: 'justFly', online: true });
  assert.deepEqual(flowFor('justFly', { way: 'planned' }, true), { picked: 'simbriefVatsim', online: true });
  assert.deepEqual(flowFor('justFly', { way: 'airline' }), { picked: 'vamsysOffline', online: false });
  assert.deepEqual(flowFor('vamsysOffline', { net: 'online' }), { picked: 'vamsysVatsim', online: true });
});

test('risk 1: what a switch says is what is saved, also where the flight could not do it now', () => {
  const view = flowsSetup();
  for (const [id, set] of [['book', () => { view.bookForMe = false; }], ['plan', () => { view.makePlan = false; }], ['file', () => { view.fileForMe = false; }], ['start', () => { view.starting.on = false; }], ['connect', () => { view.vPilot.on = false; }], ['tracker', () => { view.pegasus.on = false; }]] as const) {
    assert.equal(savedOf(view, id), true, id);
    set();
    assert.equal(savedOf(view, id), false, id);
  }
  view.pegasus.submit = true;
  assert.equal(savedOf(view, 'report'), false, 'the report goes only with the handling');
  assert.equal(step(flow({ view }), 'file').says[1], 'On: wayPoint files it after you press Dispatch, once every value matches.');
  assert.equal(step(flow(), 'file').says[1], 'Off: you file on ExNet yourself.');
  const f = flow({ view });
  assert.deepEqual([step(f, 'report').still, step(f, 'report').on, step(f, 'report').by], [true, false, 'You press Submit']);
});

test("the plan of an airline's flight has a word, one made in the pilot's browser a link to its account", () => {
  assert.equal(step(flow(), 'plan').word, 'By itself');
  const view = flowsSetup();
  change(view, 'plans', { byWayPoint: false, does: 'You generate the plan in Example Plans. wayPoint reads it' });
  assert.deepEqual([step(flow({ view }), 'plan').word, step(flow({ view }), 'plan').on], ['Yours', false]);
  view.simBriefInBrowser = true;
  const own = step(flow({ view, scenario: 'simbriefVatsim' }), 'plan');
  assert.deepEqual([own.on, own.link!.press, own.link!.args], [false, 'plg.toAccount', { plugin: 'plans' }]);
});

test('what booking brings is read before it is switched on, and in the opened step after it', () => {
  const view = flowsSetup();
  assert.deepEqual([step(flow({ view }), 'book').notes.length, step(flow({ view }), 'book').says.length], [0, 2]);
  view.bookForMe = false;
  assert.match(step(flow({ view }), 'book').notes[0], /could be affected\.$/);
});

test('the own-risk note keeps every fact, word for word, in Flows on and off and at the first start', () => {
  const note = (airline: string) => `wayPoint reads your airport and flights, and books when you press Dispatch. ${airline}'s rules don't allow unauthorised automated access. wayPoint has no approval from them yet, so your account could be affected.`;
  const view = flowsSetup();
  assert.equal(step(flow({ view }), 'book').says[0], note('Example Air'));
  view.bookForMe = false;
  assert.equal(step(flow({ view }), 'book').notes[0], note('Example Air'));
  assert.equal(bookSays().note, note('Example Air'));
});

test('what there is to know of the apps stands under them', () => {
  const view = flowsSetup();
  view.apps!.simListReadable = false;
  view.apps!.groups.at(-1)!.apps.push(...['SimAppPro', 'SimAppPro2'].map((name) => ({ id: name.toLowerCase(), name, tool: false, on: true, moment: 'beforeSim' as const, close: false, state: 'cantTell' as const })));
  view.starting.tools = [];
  const says = step(flow({ view }), 'start').says.join(' ');
  for (const one of [/drive the same hardware/, /its start list was not read/, /found and ticked at the first start/]) assert.match(says, one);
  assert.equal(step(flow({ view }), 'start').says.length, 3);
  assert.match(says, /SimAppPro and SimAppPro2 are both on/);
  assert.match(JSON.stringify(app(flow(), 'x-1').rows), /Example: ReShade's inject64\.exe needs FlightSimulator2024\.exe here/);
  // The core says when an app of the pilot's own stands on the wrong side of the sim.
  change(view, 'x-1', { does: 'Needs MSFS running. Move it below MSFS.' });
  assert.deepEqual(app(flow({ view }), 'x-1').notes, ['Needs MSFS running. Move it below MSFS.']);
});

test('V1e: signed out, a step has the way to sign in and keeps its switch; its account is led to once in every state', () => {
  const named = { site: 'book', plans: 'plan', live: 'file' } as const;
  for (const [id, name] of Object.entries(named)) for (const [state, session] of [['account', 'signedOut'], ['account', 'signedIn'], ['account', 'cantTell'], ['notSetUp', 'signedOut']] as const) for (const browser of [false, true]) {
    const view = flowsSetup(), s = load('start-empty'), say = `${id} ${state} ${session} ${browser}`;
    view.simBriefInBrowser = browser;
    change(view, id, { state });
    s.sessions = { [id]: session } as unknown as typeof s.sessions;
    s.setup.fileForMe = true;
    const one = step(flow({ view, s, scenario: id === 'plan' || id === 'plans' ? 'simbriefVatsim' : 'vamsysVatsim' }), name), leads = (all: unknown) => sameTwice(pressesIn(all));
    const shut = pressesIn([one.link, one.fix]), opened = pressesIn([one.link, one.rows]);
    assert.ok(shut.length <= 1 && opened.length === 1, say);
    assert.deepEqual([leads(shut), leads(opened)], [[], []], say);
    assert.deepEqual(opened[0].args, { plugin: id }, say);
    if (session === 'signedOut' && state === 'account' && !(browser && id === 'plans')) {
      assert.deepEqual([one.fix?.text, one.link, one.state?.text], ['Sign in', undefined, 'Not signed in'], say);
      assert.equal(one.on, true, `${say}: the switch stays`);
    } else assert.equal(one.fix, undefined, say);
    if (state === 'notSetUp') assert.equal(one.link?.text, 'Set up', say);
  }
});

test('V1e: an app closes when MSFS closes, and says so in the words of the rule for all of them', () => {
  const f = flow(), rule = step(f, 'start').rows.find((r) => r.key === 'flow-closing')!;
  assert.match(rule.label, /when MSFS closes$/);
  for (const id of ['x-1', 'wx', 'load']) assert.equal(app(f, id).rows.find((r) => r.key === `app-${id}-close`)!.label, 'Close it when MSFS closes', id);
  assert.doesNotMatch(JSON.stringify(f), /after the flight/i);
});

test('the rule for all of them says which apps close without it, true on and off, and only with an app it is true of', () => {
  const at = (closes: boolean, own = true) => {
    const view = flowsSetup();
    view.closing.on = closes;
    if (!own) for (const g of view.apps!.groups) for (const a of g.apps) if (!a.tool) a.on = false;
    const f = flow({ view });
    return { note: step(f, 'start').rows.find((r) => r.key === 'flow-closing')!.note, shown: step(f, 'start').apps!.filter((a) => a.rows.some((r) => r.key === `app-${a.id}-close`)).map((a) => a.id) };
  };
  for (const closes of [true, false]) assert.equal(at(closes).note, 'Off: apps from your own list still close by their own switch.');
  assert.ok(['wx', 'load'].every((id) => at(true).shown.includes(id)));
  // The core leaves its own tools open then: none of them shows its switch.
  assert.ok(at(false).shown.includes('x-1') && !['wx', 'load', 'chat', 'track'].some((id) => at(false).shown.includes(id)));
  assert.equal(at(false, false).note, undefined);
});

test('closing apps that run as administrator is a row of its own on the PC, off at first, and an app seen so says it', () => {
  const at = (more: Partial<FlowTold> = {}) => step(flow(more), 'start').rows.find((r) => r.key === ADMINISTRATORS), on = { ...flowsSetup(), closeAdministrators: true };
  const isOn = (row = at()) => row?.control?.kind === 'switch' && row.control.on;
  assert.deepEqual([at()!.label, at()!.note, isOn(), isOn(at({ view: on }))], ['Also close apps that run as administrator', 'Windows asks you once each time.', false, true]);
  assert.deepEqual([at({ place: 'device' }), at({ tablet: true })], [undefined, undefined]);
  const view = flowsSetup();
  versions(view, { 'x-1': { state: 'running', administrator: true }, wx: { state: 'startedBySim', administrator: true }, load: { state: 'running' } });
  const says = (id: string) => app(flow({ view }), id).says.filter((x) => /^It runs as administrator/.test(x)).length;
  assert.deepEqual(['x-1', 'wx', 'load'].map(says), [1, 1, 0]);
  // Left open for that very reason, it is said once.
  const left = (why: 'refused' | 'declined', more: Partial<FlowTold> = {}) => { const s = load('start-empty'); s.closing = { state: 'left', round: 1, secondsLeft: null, tools: [{ id: 'x-1', state: 'leftOpen', why, administrator: true }] }; return app(flow({ view, s, ...more }), 'x-1'); };
  const heard = (why: 'refused' | 'declined') => { const { notes, says: under } = left(why); return [...notes, ...under].filter((x) => /runs as administrator/.test(x)); };
  assert.deepEqual([heard('refused'), heard('declined')], [['Still open: runs as administrator.'], ['It runs as administrator.']]);
  // There the switch stands too, for who is at the PC. Once it is on, the app says another reason.
  const switchOf = (why: 'refused' | 'declined', more: Partial<FlowTold> = {}) => left(why, more).rows.find((r) => r.key === 'app-x-1-administrator');
  const { key: _, ...own } = switchOf('refused')!, { key: __, ...below } = at()!;
  assert.deepEqual(own, below);
  assert.deepEqual([switchOf('declined'), switchOf('refused', { place: 'device' }), switchOf('refused', { tablet: true })], [undefined, undefined, undefined]);
});

test('V1f.18: the line of the apps says how many are on and how many were found, two figures and never one out of the other', () => {
  const by = (f: Flow) => { const [on, found] = [true, false].map((only) => step(f, 'start').apps!.filter((a) => a.state?.text !== 'Not found' && (!only || a.on)).length); return [step(f, 'start').by, `${on} on, ${found} found`, on < found]; };
  const [says, counted, some] = by(flow());
  assert.deepEqual([says, some], [counted, true]);
});

test('V1f.18: an app that is missing is not counted as found while its plugin is off either', () => {
  for (const id of ['track', 'load']) {
    const own = { view: flowsSetup(), catalogue: flowsCatalogue() };
    change(own.view, id, { pluginOut: true, byWayPoint: false, control: null });
    const found = () => { const f = flow(own); assert.match(app(f, id).state!.text, /off$/, id); return Number(/(\d+) found$/.exec(step(f, 'start').by)![1]); }, there = found();
    change(own.view, id, { state: 'missing' });
    assert.equal(found(), there - 1, id);
  }
});

test('N5: the file names no app of its own', () => {
  assert.doesNotMatch(readFileSync(new URL('flows.ts', import.meta.url), 'utf8'), /simapp|winctrl|reshade|inject64/i);
});

test('the real flight has a row under the steps: no key, the end of the key, and it is no step', () => {
  const f = flow(), view = flowsSetup();
  assert.deepEqual([f.after.length, f.steps.length, words(f.after).includes('Add key')], [1, 6, true]);
  // V1f.26: a key is added on the PC only.
  for (const more of [{ place: 'device' }, { tablet: true }] as const) assert.ok(words(flow(more).after).includes('No key'));
  change(view, 'real', { state: 'account' });
  view.realWorld = { ...view.realWorld!, hasKey: true, last4: 'abcd' };
  assert.ok(words(flow({ view }).after).includes('Key, ending abcd'));
});

test('a line of a plugin is found again: its step, its app or its row; and an open flight is told', () => {
  const f = flow();
  assert.deepEqual(['site', 'chat', 'track', 'wx', 'real', 'nobody'].map((id) => lineAt(f, id)), [{ step: 'book' }, { step: 'connect' }, { step: 'report' }, { step: 'start', app: 'wx' }, { row: 'flow-real' }, {}]);
  assert.equal(openFlight(load('start-empty')), null);
  assert.ok(openFlight(load('cruise')));
  assert.ok(flowsViews.line());
});

// ---- The row "Version" and the word on the row (P2)

const WAITS = 'Not known if a newer version is out.', OUT = '1.1 is out. wayPoint does not install it.', AGAIN = 'After an update wayPoint asks once before it starts it again: its file has changed.', PAGE = 'https://example.com/app';
const ground = () => ({ ...load('start-empty'), flight: null });
/** An app, a tool with a switch and one that comes with the sim, each with what the core says of its version. */
const saying = (said: Partial<AppRow>, more: Partial<FlowTold> = {}) => {
  const view = flowsSetup();
  versions(view, { 'x-1': said, charts: said, chat: said, load: said });
  const f = flow({ s: ground(), view, ...more });
  return Object.fromEntries(['x-1', 'charts', 'chat', 'load'].map((id) => { const one = app(f, id); return [id, { state: one.state, rows: one.rows, row: one.rows.find((r) => r.label === 'Version') }]; }));
};
const newer = { version: '1.0', newest: '1.1', verdict: 'newer', listed: true, page: PAGE } as const;

test('the row "Version" says what the core judged, and is the first of its app', () => {
  for (const [id, { row, rows }] of Object.entries(saying(newer))) {
    assert.ok(rows[0] === row, id);
    assert.deepEqual([row!.state, row!.note, row!.more, row!.control?.kind === 'button' && row!.control.text], ['1.0', OUT, id === 'x-1' ? AGAIN : undefined, 'Not this version'], id);
    assert.deepEqual(row!.under![0].outs, [{ url: PAGE, words: `Open ${{ 'x-1': 'Example Moving Map', charts: 'Example Charts', chat: 'Example Client', load: 'Example Loader' }[id]}'s page`, press: 'flows.app.page' }], id);
  }
  assert.equal((saying(newer).chat.row!.control as { name: string }).name, 'Not this version: Example Client 1.1');
  assert.equal(saying({ ...newer, saysItself: 'asksAtStart' }).chat.row!.note, `${OUT} Example Client asks about it when it starts.`);
  assert.equal(saying({ ...newer, saysItself: 'showsIt' }).chat.row!.note, `${OUT} Example Client shows it by itself.`);
  const plain = (said: Partial<AppRow>, more?: Partial<FlowTold>) => { const { row } = saying(said, more)['x-1']; return row && [row.state, row.note, row.more, row.control, row.under?.length]; };
  assert.deepEqual(plain({ ...newer, verdict: 'leftOut', saysItself: 'showsIt' }), ['1.0', OUT, undefined, undefined, 1]);
  assert.deepEqual(plain({ version: '1.1', verdict: 'same', listed: true, page: PAGE }), ['1.1', 'No newer version is out.', undefined, undefined, undefined]);
  assert.deepEqual(plain({ version: '1.0-x', verdict: 'cantTell', listed: true, unread: true, page: PAGE }), ['1.0-x', WAITS, undefined, undefined, undefined]);
  assert.deepEqual(plain({ verdict: 'cantTell', listed: true, unread: true }), ['not read', undefined, undefined, undefined, undefined]);
  // Ahead of the list, or a list that is too old; the switch off.
  assert.deepEqual(plain({ version: '2.0', verdict: 'cantTell', listed: true, page: PAGE }), ['2.0', undefined, undefined, undefined, undefined]);
  assert.deepEqual(plain({ version: '2.0', listed: true }), ['2.0', undefined, undefined, undefined, undefined]);
  for (const nothing of [{}, { verdict: 'cantTell' }, { verdict: 'cantTell', listed: true }] as Partial<AppRow>[]) assert.equal(plain(nothing), undefined);
});

test('that wayPoint asks after an update is said only of an app it starts itself', () => {
  for (const [state, says] of [['running', AGAIN], ['notRunning', AGAIN], ['cantTell', AGAIN], ['startedBySim', undefined]] as const) assert.equal(saying({ ...newer, state })['x-1'].row!.more, says, state);
  assert.equal(saying({ ...newer, on: false })['x-1'].row!.more, undefined);
});

test('risk P2-R1: the link leads to the page of the view and nowhere else, and only over https', () => {
  for (const page of [undefined, '', 'http://example.com/app', 'javascript:alert(1)//https://example.com', '//example.com', ' https://example.com']) {
    for (const verdict of ['newer', 'leftOut'] as const) assert.equal(saying({ ...newer, verdict, page }).chat.row!.under, undefined, page);
  }
  const { row } = saying({ ...newer, newest: 'https://example.org/x', version: 'https://example.org/y' }).chat;
  assert.deepEqual(row!.under!.flatMap((u) => u.outs!.map((o) => o.url)), [PAGE]);
});

test('risk P2-R2: a phone and the tablet have the word on the row and nothing else of it', () => {
  for (const more of [{ place: 'device' }, { tablet: true }] as Partial<FlowTold>[]) {
    for (const [id, { state, row, rows }] of Object.entries(saying(newer, more))) {
      assert.deepEqual([state, row], [{ text: '1.1 is out' }, undefined], id);
      assert.doesNotMatch(JSON.stringify(rows), /flows\.app\.(skip|page)/);
    }
  }
});

test('risk P2-R3: the word has no tone, and "Not found" and the marks of a plugin come first and stand alone', () => {
  for (const { state } of Object.values(saying(newer))) assert.deepEqual(state, { text: '1.1 is out' });
  const view = flowsSetup(), c = flowsCatalogue();
  versions(view, { 'x-1': { ...newer, state: 'missing' }, chat: newer, track: newer, wx: newer });
  change(view, 'x-1', { state: 'missing' });
  change(view, 'wx', { state: 'missing' });
  plugOff({ view, catalogue: c }, 'track');
  plugOff({ view, catalogue: c }, 'chat');
  const f = flow({ s: ground(), view, catalogue: c }), at = (id: string) => app(f, id);
  for (const id of ['x-1', 'wx']) assert.deepEqual([at(id).state, at(id).rows.some((r) => r.label === 'Version')], [{ text: 'Not found', tone: 'caution' }, false], id);
  for (const id of ['track', 'chat']) assert.deepEqual([at(id).state, at(id).rows[0].label], [{ text: 'plugin off', wire: 'plg.off' }, 'Version'], id);
});

test('risk P2-R4: without a newer version there is no word, an app of no table has no sentence, and during a flight there is the number alone', () => {
  for (const said of [{ verdict: 'same' }, { verdict: 'cantTell' }, { verdict: 'cantTell', unread: true }, { verdict: 'leftOut', newest: '1.1' }, {}] as Partial<AppRow>[]) {
    for (const [id, { state }] of Object.entries(saying({ version: '1.0', listed: true, ...said }))) assert.equal(state, undefined, `${id}, ${said.verdict}`);
  }
  assert.deepEqual(saying({ version: '4.5.6', verdict: 'cantTell' })['x-1'].row, { key: 'app-x-1-version', label: 'Version', state: '4.5.6', note: undefined });
  // Also while the page still holds the setup of before the flight.
  for (const said of [newer, { version: '1.0', verdict: 'same', listed: true }, { ...newer, verdict: 'leftOut' }] as Partial<AppRow>[]) {
    for (const [id, { state, row }] of Object.entries(saying(said, { s: load('cruise') }))) assert.deepEqual([state, row!.state, row!.note, row!.more, row!.control, row!.under], [undefined, '1.0', undefined, undefined, undefined, undefined], id);
  }
});

test('newer versions change neither the count of the apps nor their order, and the first start says nothing of them', () => {
  const now = saying(newer), view = flowsSetup();
  versions(view, { 'x-1': newer, charts: newer, chat: newer, load: newer });
  const [was, is] = [flow({ s: ground() }), flow({ s: ground(), view })];
  assert.deepEqual([step(is, 'start').by, step(is, 'start').apps!.map((a) => [a.id, a.part])], [step(was, 'start').by, step(was, 'start').apps!.map((a) => [a.id, a.part])]);
  assert.ok(now.charts.row, 'one that is off has it too');
  // The field of the project is about newer versions too.
  const bare = flowsSetup();
  versions(bare, { 'x-1': { project: undefined } });
  assert.equal(JSON.stringify(flow({ s: ground(), view, noVersions: true })), JSON.stringify(flow({ s: ground(), view: bare })));
});

// ---- The project on GitHub of an app added by hand (H2)

const PROJECT = 'https://github.com/example/moving-map/releases/latest', APART = "wayPoint can't compare this project's versions with the app's.";
const field = (rows: { key: string }[]) => rows.find((r) => r.key.endsWith('-project')) as import('./settings.ts').SettingRow | undefined;

test('risk H2-R1: the field of the project stands only with the note of what GitHub sees, at an app added by hand alone, on or off', () => {
  // Added by hand and on as the setup has it, then switched off.
  for (const more of [{}, { on: false }]) {
    for (const [id, { rows }] of Object.entries(saying({ ...more, project: 'example/moving-map' }))) {
      const row = field(rows);
      if (id !== 'x-1') { assert.equal(row, undefined, id); continue; }
      assert.match(row!.note!, /asks GitHub about this project once a day\. GitHub sees that this PC follows it\. Empty: nothing is asked\./);
      assert.deepEqual([row!.label, row!.control!.kind === 'field' && [row!.control!.value, row!.control!.hint, row!.control!.press]], ['Its project on GitHub', ['example/moving-map', 'owner/project', 'flows.app.project']]);
      assert.equal(rows.at(-1)!.key, 'app-x-1-forget');
      assert.ok(rows.at(-2) === row, 'right before "Forget this app"');
    }
  }
});

test('risk H2-R2: a phone, the tablet and the first start have no field for the project, also where the answer held one', () => {
  for (const more of [{ place: 'device' }, { tablet: true }, { noVersions: true }] as Partial<FlowTold>[]) {
    assert.doesNotMatch(JSON.stringify(saying({ project: 'example/moving-map' }, more)), /moving-map|GitHub|flows\.app\.project/, JSON.stringify(more));
  }
  // A core that knows nothing of projects.
  assert.equal(field(saying({ project: undefined })['x-1'].rows), undefined);
});

test('versions that can\'t be compared are told at once in the row "Version", also without a number, and not during a flight', () => {
  const said = { version: '2.3.0', verdict: 'cantTell', listed: true, unmatched: true, project: 'example/moving-map' } as const, plain = (one: Partial<AppRow>, more?: Partial<FlowTold>) => { const { row } = saying(one, more)['x-1']; return row && [row.state, row.note]; };
  assert.deepEqual(plain(said), ['2.3.0', APART]);
  assert.deepEqual(plain({ ...said, version: undefined, unread: true }), ['not read', APART]);
  assert.deepEqual(plain({ ...said, unmatched: undefined }), ['2.3.0', undefined]);
  assert.deepEqual(plain(said, { s: load('cruise') }), ['2.3.0', undefined]);
  // At the stand nothing is said yet; once the flight is put away, all of it again.
  const at = (closed: boolean) => { const s = load('on-stand'); s.flight!.closed = s.flight!.allOver = closed; return { s }; };
  assert.deepEqual([plain(said, at(false)), plain(said, at(true))], [['2.3.0', undefined], ['2.3.0', APART]]);
  assert.deepEqual([plain(newer, at(false)), plain(newer, at(true))], [['1.0', undefined], ['1.0', OUT]]);
});

test('the link of an app with a project names GitHub and leads to the page of the view', () => {
  for (const verdict of ['newer', 'leftOut'] as const) {
    const { row } = saying({ ...newer, verdict, page: PROJECT, project: 'example/moving-map' })['x-1'];
    assert.deepEqual(row!.under![0].outs, [{ url: PROJECT, words: 'Open its project on GitHub', press: 'flows.app.page' }]);
  }
});
