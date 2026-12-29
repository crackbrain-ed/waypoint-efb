// The first start: every field and answer of the first run before it goes out by the same route, and every question has a way on.
import assert from 'node:assert/strict';
import { after, test } from 'node:test';
import { act, close, document, source, window, type Page } from '../../testing/dom.ts';
import { wholeCatalogue } from '../../testing/plugins.ts';
import { openFirst, openView, STALE, stops, tick } from '../../testing/firstLine.ts';
import { firstViews, ticked, without } from '../../testing/firstViews.ts';
import { newer, versions } from '../../testing/flowsViews.ts';
import { row } from '../../testing/flowsLine.ts';
import { differentPin, newPin } from '../../testing/pins.ts';
import { type } from '../../testing/flows.ts';
import type { SetupView } from '../../state.ts';

after(close);
const { appsOf, askedOf } = await source('/src/stage/first.ts') as typeof import('../../stage/first.ts');
const { learn, roleOf } = await source('/src/tools.ts') as typeof import('../../tools.ts');
const { nameOf } = await source('/src/wire/names.ts') as typeof import('../../wire/names.ts');
const NAME = 'What should wayPoint call you?', WAYS = 'How do you fly?', AIRLINE = "Your airline's site", PLANNER = 'Your Example Plans name', NETWORK = 'Your ExNet ID', PIN = 'A PIN';
const way = (page: Page, name: string) => { const all = page.all('.wl-row').filter((r) => r.querySelector('.wl-row__name')?.textContent === name); if (all.length !== 1) throw new Error(`${all.length} rows ${name}: ${page.all('.wl-row__name').map((l) => l.textContent).join(', ')}`); return all[0].querySelector<HTMLElement>('[role="switch"]')!; };
const ways = (page: Page) => page.all('[data-press="first.way"]').map((s) => s.getAttribute('aria-checked') === 'true');
const pins = (page: Page) => page.all<HTMLInputElement>('.wl-page-first__pins input');
const button = (page: Page, text: string) => page.all('button').find((b) => b.textContent === text) as HTMLButtonElement | undefined;
const history = () => document.querySelector<HTMLElement>('.wl-dialog');

test('risk 1: every answer goes out as the first run sent it: the same routes, the same fields, one after another', async () => {
  const { page, core, press, title, write, next, end } = await openFirst(), pin = newPin();
  assert.equal(title(), '7 apps found');
  await next();
  assert.equal(title(), NAME);
  write('  Example  ');
  await next();
  assert.equal(title(), WAYS);
  await press(way(page, 'Example Air online on ExNet'));
  assert.deepEqual(core.posts.length, 2, 'a pick is saved by Next');
  await next();
  assert.equal(title(), AIRLINE);
  await press(page.find('[data-press="first.save.book"]'));
  write(' https://air.example.com ');
  await next();
  assert.equal(title(), PLANNER);
  write(' example-pilot ');
  await next();
  assert.equal(title(), PLANNER, 'the plan that was found is read first');
  assert.match(page.text('.wl-page-first'), /XEXA/);
  await next();
  assert.equal(title(), NETWORK);
  write('100');
  await next();
  assert.equal(title(), 'Your past flights');
  await next();
  assert.equal(title(), PIN);
  for (const one of pins(page)) type(one, pin);
  await press('Done');
  const sent = core.posts.map(([to, { version, ...body }]) => { if (to !== '/api/settings/pin') assert.ok(version, to); return [to, body]; });
  assert.deepEqual(sent, [
    ['tools', { ticked: ['wx', 'msfs2024', 'load', 'chat', 'track'] }], ['name', { name: 'Example' }], ['scenarios', { scenarios: ['vamsysVatsim'] }], ['airline/window', { on: false }],
    ['airline', { value: 'https://air.example.com' }], ['simbrief', { value: 'example-pilot', from: 'firstRun' }], ['vatsim', { value: '100' }], ['/api/settings/pin', { pin }], ['done', { later: false }],
  ]);
  end();
});

test('risk 2: with nothing typed and everything skipped there is a way on at every question, to the end', async () => {
  for (const make of [firstViews.apps, firstViews.none, firstViews.device]) {
    const { page, core, press, title, end } = await openFirst(make()), seen: string[] = [];
    for (let i = 0; i < 12 && core.posts.at(-1)?.[0] !== 'done'; i++) {
      seen.push(title());
      if (title() === WAYS) await press(way(page, 'Example Air online on ExNet'));
      await press(button(page, 'Skip') ?? (title() === PIN ? 'Done' : 'Next'));
    }
    assert.deepEqual(core.posts.at(-1)![1].later, false, seen.join(', '));
    assert.deepEqual(core.posts.map(([to]) => to), ['tools', 'scenarios', 'airline/skip', 'simbrief/skip', 'vatsim/skip', 'done']);
    assert.equal(seen.includes(NAME), !core.view.apps || core.view.apps.canChange !== false, 'a phone is not asked for the name');
    end();
  }
});

test('the line shows the stops that are needed, with what became of each, and leads back to one that is behind', async () => {
  const { page, press, title, next, end } = await openFirst();
  assert.deepEqual(stops(page), ['This PC at', 'You ahead', 'Network ahead', 'Phone ahead'].flatMap((s) => (s.startsWith('Network') ? ['Planner ahead', s] : [s])).map((s) => s.replace('Network', 'ExNet')));
  await next();
  await press('Skip');
  await press(way(page, 'Example Plans offline'));
  await next();
  assert.deepEqual([title(), stops(page)], [PLANNER, ['This PC done', 'You done', 'Planner at', 'Phone ahead']]);
  await press('Skip');
  assert.deepEqual(stops(page), ['This PC done', 'You done', 'Planner skipped', 'Phone at']);
  await press('Back to Planner, skipped');
  assert.equal(title(), PLANNER);
  assert.ok(document.activeElement === page.find('.wl-page-first__title'), 'the new question is read out');
  end();
});

test('every app that was found stands there with its switch, what it does and how it was found; a switch is saved at once', async () => {
  const { page, core, press, title, next, end } = await openFirst();
  assert.equal(page.all('[data-press="flows.app.on"], [data-press="flows.startTool.start"]').length + page.all('.wl-app-rows__app').filter((a) => a.textContent!.includes('With the sim')).length > 3, true);
  assert.equal(page.all('[data-press="flows.move"]').length, 0, 'they have no order here');
  const all = page.all('.wl-app-rows__app').length;
  await press(row(page, 'Example Client').querySelector<HTMLElement>('[role="switch"]')!);
  assert.deepEqual(core.posts.map(([to, { version: _, ...b }]) => [to, b]), [['tools', { ticked: ['wx', 'msfs2024', 'load', 'chat', 'track'] }], ['starting/tool', { id: 'chat', start: false }]], 'the found ones are ticked first; the plugin itself stays on');
  assert.equal(page.all('.wl-app-rows__app').length, all);
  assert.equal(row(page, 'Example Client').querySelector('[role="switch"]')!.getAttribute('aria-checked'), 'false');
  await next();
  assert.deepEqual([title(), core.posts.length], [NAME, 2], 'what is saved is not sent again');
  end();
});

test('nothing is said of versions here: the apps stand as they do without a newer one', () => {
  const drawn = (said: boolean) => {
    const { snapshot, view, catalogue } = firstViews.apps(), one = newer('1.0', '1.1', 'https://example.com/app');
    learn(catalogue);
    if (said) versions(view, { chat: one, load: one, charts: one, wx: { version: '1.0', verdict: 'same', listed: true } });
    return appsOf({ s: { ...snapshot, flight: null }, view, catalogue, lost: false, place: 'pc', tablet: false, open: new Set() });
  };
  assert.ok(drawn(true).some((a) => a.id === 'chat'));
  assert.equal(JSON.stringify(drawn(true)), JSON.stringify(drawn(false)));
});

test('while the apps are still looked for it says so and the pilot can go on; what is found comes in', async () => {
  const told = firstViews.none();
  told.view = without(told.view, false);
  let found!: (body: unknown) => void;
  const looks = new Promise((ok) => { found = ok; });
  const { page, core, title, end } = await openFirst(told, { gets: { '/api/apps/choices?from=installed': () => looks } });
  assert.deepEqual([title(), page.all('[data-act="act.scan"]').length], ['No app found yet', 1]);
  assert.match(page.text('.wl-page-first'), /Looking on this PC\./);
  assert.equal(button(page, 'Next')!.disabled, false);
  core.view = { ...firstViews.apps().view, version: core.view.version };
  found({ apps: [] });
  for (let i = 0; i < 5; i++) await tick();
  assert.deepEqual([title(), page.all('[data-act="act.scan"]').length], ['7 apps found', 0]);
  end();
});

test('with no app found it says so, and one can be added, looked for again, or left', async () => {
  const { page, title, next, end } = await openView(firstViews.none);
  assert.equal(title(), 'No app found');
  assert.ok(button(page, 'Add an app') && button(page, 'Look again'));
  await next();
  assert.equal(title(), NAME);
  end();
  const phone = await openFirst({ ...firstViews.none(), device: true });
  assert.match(phone.page.text('.wl-page-first__says'), /on the PC/);
  assert.ok(!button(phone.page, 'Add an app'));
  phone.end();
});

test('without a connection it says so, keeps what is typed and sends nothing; what cannot be read can be read again', async () => {
  const { page, core, write, field, press, end } = await openView(firstViews.name), told1 = firstViews.name().snapshot;
  write('Example');
  page.update(told1, true);
  assert.match(page.text('.wl-root'), /isn't answering/);
  assert.equal(field().value, 'Example');
  for (const text of ['Next', 'Skip', 'Finish later']) assert.equal(button(page, text)!.disabled, true, text);
  await press('Next');
  assert.equal(core.posts.length, 0);
  page.update(told1, false);
  await press('Next');
  assert.deepEqual(core.posts.map(([to, b]) => [to, b.name]), [['name', 'Example']], 'the connection is back, and so is what was typed');
  end();
  const gone = await openFirst(firstViews.apps(), { lost: true });
  assert.match(gone.page.text('.wl-root'), /isn't answering|is back|not answering/i);
  assert.deepEqual([button(gone.page, 'Next')?.disabled ?? true, gone.core.posts.length], [true, 0]);
  gone.end();
  let broken = true, unlisted = true;
  const told = firstViews.apps(), half = await openFirst(told, { gets: { '/api/setup': () => (broken ? new Response('', { status: 500 }) : { ...told.view, version: 'v1' }) } });
  assert.match(half.page.text('.wl-page-first'), /Your setup was not read\./);
  broken = false;
  await half.press('Read again');
  assert.equal(half.title(), '7 apps found');
  half.end();
  const plugins = await openFirst(firstViews.apps(), { gets: { '/api/plugins?with=page': () => (unlisted ? new Response('', { status: 500 }) : told.catalogue) } });
  assert.match(plugins.page.text('.wl-page-first'), /The apps were not read\./);
  unlisted = false;
  await plugins.press('Read again');
  assert.equal(plugins.title(), '7 apps found');
  await plugins.next();
  assert.equal(plugins.title(), NAME, 'nothing holds the pilot up');
  plugins.end();
});

test('a refused save says why, stays, and keeps what was typed; then it can be saved', async () => {
  for (const [make, to, typed] of [[firstViews.name, 'name', 'Example'], [firstViews.airline, 'airline', 'https://air.example.com'], [firstViews.network, 'vatsim', '100']] as const) {
    const { page, core, title, field, write, next, end } = await openView(make), was = title();
    core.refuses[to] = { code: 'bad', message: 'That did not work.' };
    write(typed);
    await next();
    assert.deepEqual([title(), field().value, page.text('.wl-text-field__error')], [was, typed, 'That did not work.'], to);
    core.refuses = {};
    await next();
    assert.notEqual(title(), was);
    end();
  }
  const { page, core, title, next, end } = await openView(firstViews.apps);
  core.refuses.tools = { code: 'bad', message: 'The setup file is held.' };
  await next();
  assert.equal(title(), '7 apps found');
  assert.match(page.text('.wl-page-first'), /The setup file is held\./);
  end();
});

test('a planner name nobody has says so and stays; Skip goes on without it and it can be typed again', async () => {
  const { page, core, press, title, write, next, field, end } = await openView(firstViews.planner);
  core.view = { ...core.view, simbrief: 'none', identifier: null, proof: null };
  await press('Back to You');
  await press('Skip');
  await next();
  if (title() === AIRLINE) await press('Skip');
  assert.equal(title(), PLANNER);
  core.refuses.simbrief = { code: 'unknown', message: 'Nobody there has that name.' };
  write('nobody');
  await next();
  assert.deepEqual([title(), page.text('.wl-text-field__error')], [PLANNER, 'Nobody there has that name.']);
  await press('Skip');
  assert.equal(title(), NETWORK);
  await press('Back to Planner, skipped');
  core.refuses = {};
  assert.equal(field().value, '');
  write('example-pilot');
  await next();
  await next();
  assert.equal(title(), NETWORK);
  end();
});

test("another page's save is not written over: the refusal says so, the stored picks are shown and can then be changed", async () => {
  const { page, core, press, title, next, end } = await openView(firstViews.ways);
  assert.deepEqual(ways(page), [true, false, false, false, false]);
  await press(way(page, 'Free flight'));
  core.save({ scenarios: ['simbriefOffline'] } as Partial<SetupView>);
  await next();
  assert.equal(title(), WAYS);
  assert.match(page.text('.wl-page-first'), new RegExp(STALE.slice(0, 30)));
  assert.deepEqual(ways(page), [false, false, false, true, false]);
  await press(way(page, 'Free flight'));
  await next();
  assert.deepEqual(core.posts.at(-1)![1], { version: core.posts.at(-1)![1].version, scenarios: ['simbriefOffline', 'justFly'] });
  assert.equal(title(), PLANNER);
  end();
});

test('a refused name stands there with the stored one beside it; one that is not sent gives way to another page\'s', async () => {
  const { page, core, press, write, next, field, title, end } = await openView(firstViews.planner);
  assert.equal(field().value, 'example-pilot');
  write('other');
  assert.match(page.text('.wl-text-field'), /Saved now: example-pilot\. Next replaces it\./);
  core.refuses.simbrief = { code: 'unknown', message: 'Nobody there has that name.' };
  await next();
  assert.deepEqual([field().value, page.text('.wl-text-field__error')], ['other', 'Nobody there has that name.']);
  assert.match(page.text('.wl-text-field'), /Saved now: example-pilot/);
  // Another page saves a name; the next answer of the core brings it.
  core.save({ identifier: 'newer' } as Partial<SetupView>);
  core.refuses = {};
  await press('Back to You');
  await press('Skip');
  await next();
  if (title() === WAYS) await next();
  if (title() === AIRLINE) await press('Skip');
  assert.deepEqual([title(), field().value], [PLANNER, 'newer']);
  end();
});

test('B6-R1: what else the core answers to Finish later is read once, in its own words; the same again holds nobody up', async () => {
  const fields = [[firstViews.airline, 'airline'], [firstViews.name, 'name'], [firstViews.planner, 'simbrief'], [firstViews.network, 'vatsim']] as const;
  for (const code of ['setup-changed', 'settings-unavailable', 'bad-request']) for (const [make, to] of fields) for (const again of [true, false]) {
    const { page, core, write, press, title, end } = await openView(make), asked = title(), typed = to === 'vatsim' ? '100' : 'something', posts = () => core.posts.map(([one]) => one);
    core.refuses[to] = { code, message: 'No.' };
    write(typed);
    // Another page has saved something since.
    core.save({});
    await press('Finish later');
    assert.deepEqual([title(), posts(), page.text('.wl-text-field__error')], [asked, [to], 'No.'], `${code} ${to}`);
    assert.equal(page.all<HTMLInputElement>('.wl-page-first .wl-text-field__input')[0].value, typed);
    if (!again) core.refuses[to] = undefined;
    await press('Finish later');
    assert.deepEqual(posts(), [to, to, 'done'], `${code} ${to}`);
    const [, sent] = core.posts[1];
    assert.equal(sent.value ?? sent.name, typed);
    if (!again) assert.notEqual(sent.version, core.posts[0][1].version, 'it goes out with the version the core has now');
    end();
  }
});

test('B6-R1: an ID that is saved while its history could not be removed: that is read, and the next press leaves', async () => {
  const { page, core, write, press, end } = await openView(firstViews.network);
  core.refuses.vatsim = { code: 'history-not-removed', message: 'The ID is saved. The history is still there.' };
  write('100');
  core.save({ vatsim: 'saved', vatsimId: '100' });
  await press('Finish later');
  assert.deepEqual([core.posts.map(([one]) => one), page.text('.wl-text-field__error')], [['vatsim'], 'The ID is saved. The history is still there.']);
  await press('Finish later');
  assert.deepEqual(core.posts.map(([one]) => one), ['vatsim', 'done']);
  end();
});

test('Finish later is not held up where nobody answers the field, but by picks that could not be saved', async () => {
  const none = await openView(firstViews.airline);
  none.core.refuses.airline = { code: '', message: 'No.' };
  none.write('something');
  await none.press('Finish later');
  assert.deepEqual(none.core.posts.map(([one]) => one), ['airline', 'done']);
  none.end();
  const { page, core, press, end } = await openView(firstViews.ways);
  core.refuses.scenarios = { code: 'bad', message: 'The setup file is held.' };
  await press('Finish later');
  assert.deepEqual(core.posts.map(([one]) => one), ['scenarios']);
  assert.match(page.text('.wl-page-first'), /The setup file is held\./);
  end();
});

test('another page chose the apps meanwhile: its ticks are shown and kept', async () => {
  const { page, core, press, next, title, end } = await openFirst();
  core.save({ ...ticked(core.view, ['wx']) });
  await next();
  assert.match(page.text('.wl-page-first'), new RegExp(STALE.slice(0, 30)));
  const client = () => row(page, 'Example Client').querySelector<HTMLElement>('[role="switch"]')!;
  assert.equal(client().getAttribute('aria-checked'), 'false');
  assert.equal(page.all('.wl-page-first [data-press="plg.toPlugins"]').length, 0, 'nothing leads out of the first start');
  await press(client());
  assert.deepEqual(core.posts.at(-1)![1].ticked, ['wx', 'chat']);
  assert.equal(client().getAttribute('aria-checked'), 'true');
  core.save({ ...ticked(core.view, ['wx']) });
  core.posts.length = 1;
  await next();
  assert.deepEqual([title(), core.posts.length, core.view.tools.filter((t) => t.ticked).map((t) => t.id)], [NAME, 1, ['wx']]);
  end();
});

test('a question that is no longer needed gives way to the ways to fly', async () => {
  const { core, title, write, next, end } = await openView(firstViews.network);
  write('100');
  core.save({ scenarios: ['justFly'] } as Partial<SetupView>);
  await next();
  assert.equal(title(), WAYS);
  end();
});

test('Finish later keeps what stands there and sends no PIN', async () => {
  const at = async (make: typeof firstViews.apps, typed?: string) => {
    const one = await openView(make);
    if (typed) one.write(typed);
    await one.press('Finish later');
    one.end();
    return one.core.posts.map(([to, b]) => [to, b.value ?? b.name ?? b.later ?? b.ticked ?? b.scenarios]);
  };
  assert.deepEqual(await at(firstViews.apps), [['tools', ['wx', 'msfs2024', 'load', 'chat', 'track']], ['done', true]]);
  assert.deepEqual(await at(firstViews.name, 'Example'), [['name', 'Example'], ['done', true]]);
  assert.deepEqual(await at(firstViews.ways), [['scenarios', ['vamsysVatsim']], ['done', true]]);
  const { page, core, press, end } = await openView(firstViews.pin);
  type(pins(page)[0], newPin());
  await press('Finish later');
  assert.deepEqual(core.posts.map(([to]) => to), ['done']);
  end();
});

test('B6-R1: Finish later stays at a wrong entry and says so; cleared or corrected, it leaves', async () => {
  const STAYS = "Digits only: the number you sign in to ExNet with. That entry can't be saved. Correct it or clear the field, then press Finish later.";
  for (const [to, posts] of [['', [['done', true]]], ['100', [['vatsim', '100'], ['done', true]]]] as const) {
    const { page, core, write, press, title, end } = await openView(firstViews.network), error = () => page.text('.wl-text-field__error');
    write('12ab');
    await press('Finish later');
    await press('Finish later');
    assert.deepEqual([title(), core.posts.length, error()], [NETWORK, 0, STAYS]);
    write(to);
    assert.equal(error(), '', 'it goes with the next letter');
    await press('Finish later');
    assert.deepEqual(core.posts.map(([one, b]) => [one, b.value ?? b.later]), posts);
    end();
  }
});

test('B6-R1: an entry the core refuses stays too; cleared or corrected, Finish later leaves', async () => {
  const STAYS = "No. That entry can't be saved. Correct it or clear the field, then press Finish later.";
  // An emptied field takes only a name away. No name was saved here, so none is sent.
  for (const [make, to, code] of [[firstViews.airline, 'airline', 'bad-airline-site'], [firstViews.name, 'name', 'bad-name'], [firstViews.planner, 'simbrief', 'bad-identifier']] as const) for (const then of ['', 'right']) {
    const { page, core, write, press, title, end } = await openView(make), asked = title(), error = () => page.text('.wl-text-field__error');
    core.refuses[to] = { code, message: 'No.' };
    write('wrong');
    await press('Finish later');
    assert.deepEqual([title(), core.posts.map(([one]) => one), error()], [asked, [to], STAYS], to);
    assert.equal(page.all<HTMLInputElement>('.wl-page-first .wl-text-field__input')[0].value, 'wrong', 'what was typed stands there');
    core.refuses[to] = undefined;
    core.posts.length = 0;
    write(then);
    assert.ok(!error()!.includes('press Finish later'), to);
    await press('Finish later');
    assert.deepEqual(core.posts.map(([one, b]) => [one, b.value ?? b.name ?? b.later]), [...(then ? [[to, then]] : []), ['done', true]], to);
    end();
  }
});

test('an ID that is not a number is not sent and says why', async () => {
  const { page, core, write, next, title, end } = await openView(firstViews.network);
  write('12ab');
  await next();
  assert.deepEqual([title(), core.posts.length], [NETWORK, 0]);
  assert.match(page.text('.wl-text-field__error'), /Digits only/);
  end();
});

test('risk 5: a changed or skipped ID asks about imported history; each of the three answers is one request or none', async () => {
  const cases = [["Don't change the ID", null], ['Keep it', 'keep'], ['Remove the imported history', 'remove']] as const;
  for (const how of ['Next', 'Skip']) for (const [words, choice] of cases) {
    const told = firstViews.network();
    Object.assign(told.view, { vatsim: 'saved', vatsimId: '100' });
    const { core, press, title, write, end } = await openFirst(told, { imported: true });
    for (let i = 0; i < 8 && title() !== NETWORK; i++) await press('Next');
    core.posts.length = 0;
    if (how === 'Next') write('200');
    await press(how);
    assert.equal(core.posts.length, 1);
    assert.match(history()!.textContent!, /You have imported ExNet history/);
    await press([...history()!.querySelectorAll<HTMLElement>('button')].find((b) => b.textContent === words)!);
    assert.ok(!history());
    assert.deepEqual(core.posts.slice(1).map(([to, b]) => [to, b.history, b.value]), choice ? [[how === 'Next' ? 'vatsim' : 'vatsim/skip', choice, how === 'Next' ? '200' : undefined]] : [], `${how}, ${words}`);
    assert.equal(title() === NETWORK, !choice);
    end();
  }
  const plain = await openView(firstViews.network);
  plain.write('200');
  await plain.next();
  assert.ok(!history());
  plain.end();
});

test('risk 3: a PIN is checked, sent once to its own route, and stands nowhere in the page, the storage or a log', async () => {
  const pin = newPin(), other = differentPin(pin), said: string[] = [], real = { ...console };
  for (const how of ['log', 'info', 'warn', 'error', 'debug'] as const) console[how] = (...a: unknown[]) => { said.push(a.map(String).join(' ')); };
  try {
    const { page, core, press, end } = await openView(firstViews.pin);
    const wrong = async (a: string, b: string) => { type(pins(page)[0], a); type(pins(page)[1], b); await press('Done'); return page.text('.wl-page-first__pins'); };
    assert.match(await wrong('12', '12'), /Use 4 to 8 digits\./);
    assert.match(await wrong(pin, other), /The two PINs are different\./);
    assert.equal(core.posts.length, 0);
    core.refuses['/api/settings/pin'] = { code: 'bad', message: 'The PIN could not be saved.' };
    assert.match(await wrong(pin, pin), /The PIN could not be saved\./);
    assert.deepEqual(core.posts.map(([to]) => to), ['/api/settings/pin'], 'the first start is not ended over it');
    core.refuses = {};
    const held = () => document.documentElement.outerHTML + JSON.stringify([{ ...window.localStorage }, { ...window.sessionStorage }, window.location.href, core.view]);
    assert.ok(!held().includes(pin));
    await press('Done');
    assert.deepEqual(core.posts.slice(1).map(([to]) => to), ['/api/settings/pin', 'done']);
    assert.ok(!held().includes(pin) && !JSON.stringify(core.posts.at(-1)).includes(pin));
    end();
  } finally { Object.assign(console, real); }
  assert.ok(!said.join().includes(pin) && !said.join().includes(other));
});

test('risk 3: a PIN that is on is said and not asked again; on a phone it is left to the PC', async () => {
  const on = await openView(() => ({ ...firstViews.pin(), at: 'apps', pinSet: true }));
  await on.to('The PIN is on');
  assert.deepEqual([pins(on.page).length, !!button(on.page, 'Skip')], [0, false]);
  await on.press('Done');
  assert.deepEqual(on.core.posts.map(([to]) => to), ['done']);
  on.end();
  const phone = await openView(() => ({ ...firstViews.device(), at: 'pin' }));
  assert.deepEqual([pins(phone.page).length, /on the PC/.test(phone.page.text('.wl-page-first__says'))], [0, true]);
  phone.end();
});

test('risk 4: the name goes only to its own route and is kept nowhere in the browser', async () => {
  const { core, write, next, title, end } = await openView(firstViews.name);
  write('Example Filler');
  await next();
  assert.equal(title(), WAYS);
  assert.deepEqual(core.posts.map(([to, b]) => [to, b.name]), [['name', 'Example Filler']]);
  assert.ok(!JSON.stringify([{ ...window.localStorage }, { ...window.sessionStorage }, window.location.href]).includes('Example Filler'));
  await next();
  assert.ok(!JSON.stringify(core.posts.slice(1)).includes('Example Filler'));
  end();
});

test('V1e: there is nothing to find for a new PIN: where it is asked stands there, on the PC alone', async () => {
  const { page, end } = await openView(firstViews.pin);
  assert.ok(!page.text('.wl-page-first').includes('asked only by phones'));
  assert.equal(page.all('[data-press="acct.where"]').length, 0);
  assert.match(page.text('.wl-page-first'), /It is asked on phones and tablets, and on this PC when wayPoint starts and after it locks\./);
  // Nobody has forgotten a PIN that is only being made up.
  assert.doesNotMatch(page.text('.wl-page-first'), /Forgot it/);
  end();
  const on = await openView(() => ({ ...firstViews.pin(), at: 'apps', pinSet: true }));
  await on.to('The PIN is on');
  assert.equal(on.page.all('[data-press="acct.where"]').length, 0);
  on.end();
  const phone = await openView(() => ({ ...firstViews.device(), at: 'pin' }));
  assert.equal(phone.page.all('[data-press="acct.where"]').length, 0);
  assert.doesNotMatch(phone.page.text('.wl-page-first'), /Forgot it/);
  phone.end();
});

test('a refusal stands at the question it came from, not at the next one and not at one before', async () => {
  const name = await openView(firstViews.name);
  name.core.refuses.name = { code: 'bad', message: 'That name did not work.' };
  name.write('Example');
  await name.next();
  assert.match(name.words(), /That name did not work\./);
  await name.press('Skip');
  assert.equal(name.title(), WAYS);
  assert.ok(!name.words().includes('did not work'));
  name.end();
  const planner = await openView(firstViews.planner);
  planner.core.refuses.simbrief = { code: 'unknown', message: 'Nobody there has that name.' };
  planner.write('nobody');
  await planner.next();
  await planner.press('Back to You');
  assert.equal(planner.title(), NAME);
  assert.ok(!planner.words().includes('Nobody there'));
  planner.end();
  const later = await openView(firstViews.apps);
  later.core.refuses.done = { code: 'bad', message: 'The setup file is held.' };
  await later.press('Finish later');
  assert.match(later.words(), /The setup file is held\./);
  await later.next();
  assert.ok(later.title() === NAME && !later.words().includes('is held'));
  later.end();
});

test('while the plugins are read, or cannot be, the page never says that no app was found', async () => {
  let give!: (body: unknown) => void;
  const told = firstViews.apps(), slow = await openFirst(told, { gets: { '/api/plugins?with=page': () => new Promise((ok) => { give = ok; }) } });
  assert.deepEqual([slow.title(), slow.words().includes('Add one here')], ['Reading your apps', false]);
  assert.equal(button(slow.page, 'Next')!.disabled, false);
  give(told.catalogue);
  for (let i = 0; i < 5; i++) await tick();
  assert.equal(slow.title(), '7 apps found');
  slow.end();
  const failed = await openFirst(firstViews.apps(), { gets: { '/api/plugins?with=page': () => new Response('', { status: 500 }) } });
  assert.equal(failed.title(), 'Your apps');
  assert.match(failed.words(), /The apps were not read\./);
  assert.ok(!/No app found|Add one here/.test(failed.words()));
  failed.end();
});

test('after Enter has saved the planner name the field keeps the focus, and a second Enter goes on', async () => {
  const { page, core, title, field, write, settle, end } = await openView(() => ({ ...firstViews.planner(), view: { ...firstViews.planner().view, simbrief: 'none', identifier: null, proof: null } as SetupView }));
  const enter = async () => { act(() => { document.activeElement!.dispatchEvent(new window.KeyboardEvent('keydown', { key: 'Enter', bubbles: true })); }); await settle(); };
  act(() => field().focus());
  write('example-pilot');
  await enter();
  assert.deepEqual([title(), core.posts.length], [PLANNER, 1]);
  assert.ok(document.activeElement === field(), 'the focus is in the field');
  await enter();
  assert.equal(title(), NETWORK);
  assert.ok(document.activeElement === page.find('.wl-page-first__title'));
  end();
});

test('with an app for loading and one for the ground both ticked, it says which does fuel and boarding', () => {
  learn(wholeCatalogue());
  const view = firstViews.apps().view, found = (ids: string[]) => ({ ...view, detected: ids.map((id) => ({ id, found: true, via: null })) }) as SetupView, at = { apps: 2, list: 'read', looking: false, pinSet: false, here: true } as const;
  const [loader, ground] = (['loading', 'handling'] as const).map((role) => wholeCatalogue().plugins.map((p) => p.id).find((id) => roleOf(id) === role)!);
  assert.ok(loader && ground);
  assert.deepEqual(askedOf('apps', found([loader, ground]), at).under, [`Fuel and boarding: ${nameOf(loader)} with ${nameOf(ground)}, the one loader found.`]);
  assert.deepEqual(askedOf('apps', found([loader]), at).under, []);
  assert.deepEqual(askedOf('apps', { ...found([loader, ground]), toolsChosen: true, tools: [{ id: loader, found: true, ticked: true }] } as SetupView, at).under, []);
});

test('"Where do I find it?" stands at each field of a service, closed until it is pressed', async () => {
  for (const make of [firstViews.planner]) {
    const { page, press, title, end } = await openView(make), row = page.all('.wl-page-first button').find((b) => /Where do I find it/.test(b.textContent! + (b.getAttribute('aria-label') ?? '')) || b.getAttribute('data-press') === 'acct.help');
    assert.ok(row, title());
    const before = page.text('.wl-page-first').length;
    await press(row!);
    assert.ok(page.text('.wl-page-first').length > before, title());
    end();
  }
});

const uses = (page: Page) => row(page, 'Example Loader').querySelector<HTMLElement>('[role="switch"]')!;
const places = (page: Page) => page.all('.wl-app-rows__name').map((n) => n.textContent);

test('kept 1: an app that comes with the sim has the switch "Use" of Plugins: one press, one request, and the others keep their ticks', async () => {
  const { page, core, press, next, title, end } = await openFirst(), before = places(page);
  assert.deepEqual(['aria-label', 'data-press', 'aria-checked'].map((name) => uses(page).getAttribute(name)), ['Use Example Loader', 'plg.use.app', 'true']);
  await press(uses(page));
  assert.deepEqual(core.posts.map(([to, { version: _, ...b }]) => [to, b]), [['tools', { ticked: ['wx', 'msfs2024', 'chat', 'track'] }]]);
  assert.equal(uses(page).getAttribute('aria-checked'), 'false', 'its row stays, for the way back');
  assert.deepEqual(places(page), before, 'no row moves');
  await next();
  assert.deepEqual([title(), core.posts.length, core.view.tools.find((t) => t.id === 'load')!.ticked], [NAME, 1, false], 'Next does not tick it again');
  await press(page.all('[data-press="first.stop"]')[0]);
  await press(uses(page));
  assert.deepEqual([...core.posts.at(-1)![1].ticked as string[]].sort(), ['chat', 'load', 'msfs2024', 'track', 'wx']);
  assert.equal(uses(page).getAttribute('aria-checked'), 'true');
  end();
});

test('kept 1: a refused "Use" says why at its row and stays as it was', async () => {
  const { page, core, press, end } = await openFirst();
  core.refuses.tools = { code: 'x', message: 'The disk is full.' };
  await press(uses(page));
  assert.equal(uses(page).getAttribute('aria-checked'), 'true');
  assert.match(row(page, 'Example Loader').textContent!, /The disk is full\./);
  end();
});

test('kept 1: a phone has the same switch as in Plugins there, and nothing else of the app', async () => {
  const { page, core, press, end } = await openFirst(firstViews.device());
  assert.deepEqual([...row(page, 'Example Loader').querySelectorAll<HTMLElement>('[data-press]')].map((e) => e.dataset.press), ['flows.app.open', 'plg.use.app']);
  assert.equal(page.all('[data-press="plg.use.plugin"], [data-press="flows.add.open"], [data-press="flows.scan"]').length, 0);
  await press(uses(page));
  assert.deepEqual(core.posts.map(([to]) => to), ['tools']);
  end();
});

test('kept 1: where Plugins has no switch for it, or could not read it, there is none here', async () => {
  const none = firstViews.apps();
  delete none.catalogue.plugins.find((p) => p.id === 'load')!.ticked;
  const unread = firstViews.apps();
  unread.snapshot.plugins = [{ id: 'load', reason: 'The settings could not be read.' }] as never;
  for (const told of [none, unread]) {
    const { page, end } = await openFirst(told);
    assert.equal(page.all('[data-press="plg.use.app"]').length, 0);
    assert.match(row(page, 'Example Loader').textContent!, /With the sim/);
    end();
  }
});
