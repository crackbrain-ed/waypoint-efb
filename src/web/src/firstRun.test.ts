import assert from 'node:assert/strict';
import { after, test } from 'node:test';
import type { SetupPost } from './answer.ts';
import type { SetupView } from './state.ts';
import { act, close, render, window, type Page } from './testing/dom.ts';
import { load, loadSetup } from './testing/snapshots.ts';
import { differentPin, newPin } from './testing/pins.ts';
const PIN = newPin();
const OTHER = differentPin(PIN);

after(close);
const tick = () => act(async () => {});

const first = () => {
  const snapshot = load('start-empty');
  snapshot.setup!.stored = false;
  return snapshot;
};

function type(page: Page, selector: string, value: string) {
  const input = page.find<HTMLInputElement>(selector);
  const set = Object.getOwnPropertyDescriptor(window.HTMLInputElement.prototype, 'value')!.set!;
  act(() => {
    set.call(input, value);
    input.dispatchEvent(new window.Event('input', { bubbles: true }));
  });
}

/** The core as the wizard sees it: it keeps the name trimmed and answers with its proof or its problem. */
function core(start: SetupView, problem: string | null = null) {
  let view: SetupView = { ...start, identifier: null, simbrief: 'none', proof: null, proofProblem: null };
  return async (post: SetupPost): Promise<SetupView> => {
    if (post[0] === 'simbrief') {
      const { value } = post[1] as { value: string };
      view = { ...view, identifier: value.trim(), simbrief: 'saved', proofProblem: problem,
        proof: problem ? null : loadSetup('identifier').proof };
    }
    if (post[0] === 'simbrief/skip') view = { ...view, identifier: null, simbrief: 'skipped', proof: null, proofProblem: null };
    return view;
  };
}

/** The wizard on its identifier step. */
async function identifiers(problem: string | null = null) {
  const start = { ...loadSetup('identifier'), identifier: null, simbrief: 'none' as const, proof: null };
  const page = render(first(), { setup: start, postSetup: core(start, problem) });
  await tick();
  for (const name of ['Set up', 'Continue', 'Continue']) {
    page.click(page.button(name));
    await tick();
  }
  page.setupPosts.length = 0;
  return page;
}

const names = (page: Page) => page.setupPosts.filter((p) => p[0] === 'simbrief');
const press = async (page: Page, target: string | Element) => {
  page.click(target);
  await tick();
};

test('a typed name is saved trimmed, the page stays for its proof, and the next press moves on', async () => {
  const page = await identifiers();
  type(page, '#id-simbrief-in', 'example-pilot ');
  await press(page, page.button('Continue'));
  assert.deepEqual(names(page), [['simbrief', { value: 'example-pilot', from: 'firstRun' }]]);
  assert.match(page.text('#id-simbrief-state'), /^Latest plan there/);
  await press(page, page.button('Continue'));
  assert.equal(names(page).length, 1);
  assert.equal(page.text('h1'), 'Protect wayPoint with a PIN');
  await press(page, page.button('Continue'));
  assert.equal(page.text('h1'), 'You are set');
  page.unmount();
});

test('a name SimBrief does not know says so under the field', async () => {
  const page = await identifiers("SimBrief doesn't know that name or pilot ID.");
  type(page, '#id-simbrief-in', 'wrong');
  await press(page, page.button('Continue'));
  assert.equal(page.text('#id-simbrief-state'), "SimBrief doesn't know that name or pilot ID.");
  page.unmount();
});

test('Skip shows skipped also after a wrong name, and the name can be added again', async () => {
  const page = await identifiers("SimBrief doesn't know that name or pilot ID.");
  type(page, '#id-simbrief-in', 'wrong');
  await press(page, page.button('Continue'));
  await press(page, page.find('[aria-label="Skip SimBrief"]'));
  assert.match(page.text('.wp-setup-id__skipped'), /^Skipped/);
  await press(page, page.find('.wp-setup-id__field a'));
  assert.equal(page.find<HTMLInputElement>('#id-simbrief-in').value, '');
  page.unmount();
});

test('a refused setup post keeps the step and says why', async () => {
  const page = render(first(), {
    setup: loadSetup('scenarios'), postSetup: async () => { throw new Error("wayPoint can't save your setup. Nothing was changed."); },
  });
  await tick();
  await press(page, page.button('Set up'));
  await press(page, page.button('Continue'));
  assert.equal(page.text('h1'), 'Which scenarios will you fly?');
  assert.match(page.text('.wp-banner'), /can't save your setup/);
  page.unmount();
});

test('Finish later keeps what is on the step, then lands on Start', async () => {
  const page = await identifiers();
  type(page, '#id-simbrief-in', 'example-pilot');
  await press(page, page.find('.wp-wizard__head a'));
  assert.deepEqual(page.setupPosts, [['simbrief', { value: 'example-pilot', from: 'firstRun' }], ['done', { later: true }]]);
  const stored = load('start-empty');
  page.update(stored);
  assert.ok(page.find('.wp-start'));
  page.unmount();
});

test('Finish later on the found step posts the ticks', async () => {
  const start = loadSetup('found');
  const page = render(first(), { setup: start, postSetup: async () => start });
  await tick();
  await press(page, page.button('Set up'));
  await press(page, page.button('Continue'));
  await press(page, page.button('Use GSX'));
  page.setupPosts.length = 0;
  await press(page, page.find('.wp-wizard__head a'));
  assert.equal(page.setupPosts[0][0], 'tools');
  assert.ok(!(page.setupPosts[0][1] as { ticked: string[] }).ticked.includes('gsx'));
  assert.deepEqual(page.setupPosts[1], ['done', { later: true }]);
  page.unmount();
});

test('a refused write reads the setup again', async () => {
  let start: SetupView = { ...loadSetup('identifier'), identifier: null, simbrief: 'none', proof: null, scenarios: [] };
  const page = render(first(), {
    setup: () => start,
    postSetup: async () => {
      start = { ...start, scenarios: ['justFly'] };
      throw new Error("wayPoint can't save your setup. Nothing was changed.");
    },
  });
  await tick();
  await press(page, page.button('Set up'));
  await press(page, page.button('Continue'));
  assert.equal(page.find('[role="checkbox"][aria-checked="true"]').textContent!.includes('Free flight'), true);
  page.unmount();
});

const refused = 'Your setup has changed since this page showed it. Nothing was saved: check it and try again.';

/** A core that keeps a settings version and refuses a post from an older one. `save` is another page's write. */
function versioned(change: Partial<SetupView> = {}) {
  let count = 1;
  let view: SetupView = { ...loadSetup('identifier'), identifier: null, simbrief: 'none', proof: null, proofProblem: null, ...change, version: 'v1' };
  const save = (next: Partial<SetupView>) => (view = { ...view, ...next, version: `v${++count}` });
  const ticks = (ids: string[]) => view.tools.map((t) => ({ ...t, ticked: ids.includes(t.id) }));
  const postSetup = async (post: SetupPost, version: string): Promise<SetupView> => {
    if (version !== view.version) throw new Error(refused);
    if (post[0] === 'scenarios') return save(post[1]);
    if (post[0] === 'tools') return save({ tools: ticks(post[1].ticked), toolsChosen: true });
    if (post[0] === 'simbrief') return save({ identifier: post[1].value, simbrief: 'saved' });
    if (post[0] === 'simbrief/skip') return save({ identifier: null, simbrief: 'skipped' });
    return save({});
  };
  return { setup: () => view, save, ticks, postSetup };
}

/** The wizard after "Set up" and as many presses of Continue. */
async function walk(options: Parameters<typeof render>[1], continues = 0) {
  const page = render(first(), options);
  await tick();
  await press(page, page.button('Set up'));
  for (let i = 0; i < continues; i++) await press(page, page.button('Continue'));
  return page;
}

const picks = (page: Page) => page.all('.wp-flow-check').map((c) => c.getAttribute('aria-checked') === 'true');
const ticked = (page: Page) => page.all('.wp-checkbox').map((c) => c.getAttribute('aria-checked') === 'true');
const back = (page: Page) => press(page, page.all('a').find((a) => a.textContent!.trim() === 'Back')!);

test('a page that missed another page\'s save is refused, shows the stored picks and can then save', async () => {
  const core = versioned({ scenarios: [] });
  const page = await walk(core);
  await press(page, page.all('.wp-flow-check')[4]);
  core.save({ scenarios: ['simbriefOffline'] });
  await press(page, page.button('Continue'));
  assert.equal(page.text('h1'), 'Which scenarios will you fly?');
  assert.ok(page.text('.wp-banner').includes(refused));
  assert.deepEqual(picks(page), [false, false, false, true, false]);
  await press(page, page.button('Continue'));
  assert.equal(page.text('h1'), 'Found on this PC');
  assert.deepEqual(page.setupVersions, ['v1', 'v2']);
  page.unmount();
});

test('Finish later sends the second post with the version of the first answer', async () => {
  const core = versioned();
  const page = await walk(core);
  await press(page, page.find('.wp-wizard__head a'));
  assert.deepEqual(page.setupPosts.map((p) => p[0]), ['scenarios', 'done']);
  assert.deepEqual(page.setupVersions, ['v1', 'v2']);
  assert.equal(page.app.querySelector('.wp-banner'), null);
  page.unmount();
});

test('picks another page saved during the SimBrief read are shown on Back', async () => {
  const core = versioned({ scenarios: ['simbriefOffline'] });
  const page = await walk({
    setup: core.setup,
    postSetup: async (post, version) => {
      const answer = await core.postSetup(post, version);
      return post[0] === 'simbrief' ? core.save({ scenarios: ['simbriefOffline'] }) : answer;
    },
  });
  await press(page, page.all('.wp-flow-check')[4]);
  await press(page, page.button('Continue'));
  await press(page, page.button('Continue'));
  type(page, '#id-simbrief-in', 'example-pilot');
  await press(page, page.button('Continue'));
  await back(page);
  await back(page);
  assert.deepEqual(picks(page), [false, false, false, true, false]);
  page.unmount();
});

for (const [what, others, shown] of [
  ['unticking every tool is still shown after Continue and Back', null, false],
  ['another page\'s ticks that arrive with the SimBrief answer are shown over unticking every tool', true, true],
] as const) {
  test(what, async () => {
    const core = versioned();
    const page = await walk({
      setup: core.setup,
      postSetup: async (post, version) => {
        const answer = await core.postSetup(post, version);
        return others && post[0] === 'simbrief' ? core.save({ tools: core.ticks(answer.tools.map((t) => t.id)) }) : answer;
      },
    }, 1);
    for (const box of page.all('.wp-checkbox')) if (box.getAttribute('aria-checked') === 'true') await press(page, box);
    await press(page, page.button('Continue'));
    await back(page);
    assert.ok(ticked(page).length > 0 && ticked(page).every((on) => !on));
    await press(page, page.button('Continue'));
    type(page, '#id-simbrief-in', 'example-pilot');
    await press(page, page.button('Continue'));
    await back(page);
    assert.ok(ticked(page).every((on) => on === shown));
    page.unmount();
  });
}

test('a saved name is not written back over another page\'s name', async () => {
  const core = versioned();
  const page = await walk(core, 2);
  type(page, '#id-simbrief-in', 'example-pilot ');
  await press(page, page.button('Continue'));
  await press(page, page.button('Continue'));
  await press(page, page.button('Continue'));
  core.save({ identifier: 'other-pilot' });
  await press(page, page.button('Start a flight'));
  assert.ok(page.text('.wp-banner').includes(refused));
  await press(page, page.find('[aria-label="Change SimBrief"]'));
  assert.equal(page.find<HTMLInputElement>('#id-simbrief-in').value, 'other-pilot');
  page.setupPosts.length = 0;
  await press(page, page.find('.wp-wizard__head a'));
  assert.deepEqual(page.setupPosts, [['done', { later: true }]]);
  page.unmount();
});

test('the identifier step gives way when another page drops its scenario', async () => {
  const core = versioned();
  const page = await walk(core, 2);
  type(page, '#id-simbrief-in', 'example-pilot');
  core.save({ scenarios: ['justFly'] });
  await press(page, page.button('Continue'));
  assert.equal(page.text('h1'), 'Found on this PC');
  assert.match(page.text('.wp-wizard__count'), /^Step 2 of 3 · Next: Protect with a PIN/);
  page.setupPosts.length = 0;
  await press(page, page.find('.wp-wizard__head a'));
  assert.deepEqual(page.setupPosts.map((p) => p[0]), ['tools', 'done']);
  page.unmount();
});

/** A SimBrief answer held open: `answer` lets it through, built then, as the core builds it after the read. */
function slowRead(core: ReturnType<typeof versioned>) {
  let answer = () => {};
  const postSetup = async (post: SetupPost, version: string): Promise<SetupView> => {
    const saved = await core.postSetup(post, version);
    if (post[0] !== 'simbrief') return saved;
    await new Promise<void>((resolve) => { answer = resolve; });
    return core.setup();
  };
  return { setup: core.setup, postSetup, answer: () => act(async () => answer()) };
}

/** The identifier step with a name saved and its read still running. */
async function reading(core: ReturnType<typeof versioned>) {
  const slow = slowRead(core);
  const page = await walk(slow, 2);
  type(page, '#id-simbrief-in', 'example-pilot');
  await press(page, page.button('Continue'));
  return { page, answer: slow.answer };
}

test('a pick changed during the SimBrief read gives way to the picks another page saved', async () => {
  const core = versioned({ scenarios: ['simbriefOffline'] });
  const { page, answer } = await reading(core);
  await back(page);
  await back(page);
  await press(page, page.all('.wp-flow-check')[4]);
  core.save({ scenarios: [] });
  await answer();
  assert.deepEqual(picks(page), [false, false, false, false, false]);
  page.unmount();
});

test('an untick made during the SimBrief read is kept and saved', async () => {
  const core = versioned();
  const { page, answer } = await reading(core);
  await back(page);
  await press(page, page.all('.wp-checkbox')[0]);
  await answer();
  assert.equal(ticked(page)[0], false);
  await press(page, page.button('Continue'));
  assert.equal(core.setup().tools[0].ticked, false);
  page.unmount();
});

for (const [what, others, field] of [
  ['a name edited during the read is kept', null, 'edited-pilot'],
  ['a name edited during the read gives way to another page\'s name', { identifier: 'other-pilot' }, 'other-pilot'],
  ['a name edited during the read gives way to another page\'s skip', { identifier: null, simbrief: 'skipped' }, null],
] as const) {
  test(what, async () => {
    const core = versioned();
    const { page, answer } = await reading(core);
    type(page, '#id-simbrief-in', 'edited-pilot');
    if (others) core.save(others);
    await answer();
    if (field === null) assert.match(page.text('.wp-setup-id__skipped'), /^Skipped/);
    else assert.equal(page.find<HTMLInputElement>('#id-simbrief-in').value, field);
    page.unmount();
  });
}

test('a refused page shows that another page unticked every tool, and keeps it', async () => {
  const core = versioned();
  const page = await walk(core, 1);
  core.save({ tools: core.ticks([]), toolsChosen: true });
  await press(page, page.button('Continue'));
  assert.ok(page.text('.wp-banner').includes(refused));
  assert.ok(ticked(page).length > 0 && ticked(page).every((on) => !on));
  await press(page, page.button('Continue'));
  assert.ok(core.setup().tools.every((t) => !t.ticked));
  page.unmount();
});

test('a name typed and left unsaved gives way when a refusal on another step brings another page\'s name', async () => {
  const core = versioned();
  const page = await walk(core, 2);
  type(page, '#id-simbrief-in', 'example-pilot');
  await back(page);
  core.save({ identifier: 'other-pilot', simbrief: 'saved' });
  await press(page, page.button('Continue'));
  assert.ok(page.text('.wp-banner').includes(refused));
  await press(page, page.button('Continue'));
  assert.equal(page.find<HTMLInputElement>('#id-simbrief-in').value, 'other-pilot');
  await press(page, page.button('Continue'));
  assert.equal(core.setup().identifier, 'other-pilot');
  page.unmount();
});

test('a refused name is kept, with the stored name shown beside it for as long as they differ', async () => {
  const core = versioned();
  const page = await walk(core, 2);
  type(page, '#id-simbrief-in', 'example-pilot');
  core.save({ identifier: 'other-pilot', simbrief: 'saved' });
  await press(page, page.button('Continue'));
  const shown = () => {
    assert.equal(page.find<HTMLInputElement>('#id-simbrief-in').value, 'example-pilot');
    assert.equal(page.text('#id-simbrief-state'), 'Saved now: other-pilot. Continue replaces it.');
  };
  shown();
  await back(page);
  await press(page, page.button('Continue'));
  shown();
  page.unmount();
});

/** The wizard on its PIN step, with what the page asked the core to set. */
async function pinStep(pinSet = false) {
  const start = { ...loadSetup('identifier'), identifier: null, simbrief: 'none' as const, proof: null };
  const set: [string, string | undefined][] = [];
  const page = render(first(), {
    setup: start, postSetup: core(start),
    lock: { locked: false, pinSet, waitSeconds: 0, asksWaiting: 0 },
    pin: { set: async (pin, current) => { set.push([pin, current]); } },
  });
  await tick();
  for (const name of ['Set up', 'Continue', 'Continue', 'Continue']) {
    page.click(page.button(name));
    await tick();
  }
  page.setupPosts.length = 0;
  return { page, set };
}

test('the PIN step is last before the summary, and an empty Continue or Skip goes on without a call', async () => {
  for (const leave of ['Continue', 'Skip the PIN'] as const) {
    const { page, set } = await pinStep();
    assert.equal(page.text('h1'), 'Protect wayPoint with a PIN');
    assert.match(page.text('.wp-wizard__count'), /^Step 4 of 4/);
    await press(page, leave === 'Continue' ? page.button(leave) : page.find(`[aria-label="${leave}"]`));
    assert.equal(page.text('h1'), 'You are set');
    assert.deepEqual(set, []);
    page.unmount();
  }
});

test('two different PINs or a short one are not saved; a good pair is, and goes on', async () => {
  const { page, set } = await pinStep();
  type(page, '#first-pin', PIN);
  type(page, '#first-pin-repeat', OTHER);
  await press(page, page.button('Continue'));
  assert.equal(page.text('#first-pin-repeat-error'), 'The two PINs are different.');
  type(page, '#first-pin', '12');
  await press(page, page.button('Continue'));
  assert.equal(page.text('#first-pin-error'), 'Use 4 to 8 digits.');
  assert.deepEqual(set, []);
  type(page, '#first-pin', PIN);
  type(page, '#first-pin-repeat', PIN);
  await press(page, page.button('Continue'));
  assert.deepEqual(set, [[PIN, undefined]]);
  assert.equal(page.text('h1'), 'You are set');
  page.unmount();
});

test('Finish later saves no half-typed PIN, and a PIN already on is said and kept', async () => {
  const { page, set } = await pinStep();
  type(page, '#first-pin', '4815');
  await press(page, page.find('.wp-wizard__head a'));
  assert.deepEqual(set, []);
  page.unmount();
  const again = await pinStep(true);
  assert.equal(again.page.text('.wp-wizard__lead'), 'The PIN is on. Change it any time in Settings, under Phone and tablet.');
  assert.equal(again.page.all('#first-pin').length, 0);
  await press(again.page, again.page.button('Continue'));
  assert.equal(again.page.text('h1'), 'You are set');
  assert.deepEqual(again.set, []);
  again.page.unmount();
});

/** The identifiers step of an airline flight, nothing saved yet. */
const airlineStep = async (postSetup?: Parameters<typeof render>[1] extends infer O ? O extends { postSetup?: infer P } ? P : never : never) => {
  const view = { ...loadSetup('vamsys-identifier-skipped'), airline: 'none' as const, airlineSite: null, vatsim: 'none' as const, vatsimId: null, simbrief: 'saved' as const };
  const page = render(first(), { setup: view, postSetup: postSetup ?? (async () => view) });
  await tick();
  await press(page, page.button('Set up'));
  for (let i = 0; i < 2; i++) await press(page, page.button('Continue'));
  page.setupPosts.length = 0;
  return page;
};

test('the airline field says that wayPoint lists the airlines of a pilot of several', async () => {
  const page = await airlineStep();
  const hint = page.find('#id-airline').closest('.wp-setup-id')!.querySelector('.wp-setup-id__where')!;
  assert.match(hint.textContent!, /If you fly for several airlines, wayPoint lists them here once you are signed in\.$/);
  page.unmount();
});

test('the airline site is saved with Finish later and can be skipped', async () => {
  const page = await airlineStep();
  type(page, '#id-airline-in', 'https://airline.example');
  await press(page, page.find('.wp-wizard__head a'));
  assert.deepEqual(page.setupPosts, [['airline', { value: 'https://airline.example' }], ['done', { later: true }]]);
  page.unmount();
  const again = await airlineStep();
  await press(again, again.find('a[aria-label="Skip the airline site"]'));
  assert.deepEqual(again.setupPosts, [['airline/skip']]);
  again.unmount();
});

test('a refused airline address does not block Finish later', async () => {
  const page = await airlineStep(async (post) => {
    if (post[0] === 'airline') throw new Error('That is not an address.');
    return { ...loadSetup('vamsys-identifier-skipped'), airline: 'none' as const, airlineSite: null, vatsim: 'none' as const, vatsimId: null, simbrief: 'saved' as const };
  });
  type(page, '#id-airline-in', 'nonsense');
  await press(page, page.find('.wp-wizard__head a'));
  assert.deepEqual(page.setupPosts, [['airline', { value: 'nonsense' }], ['done', { later: true }]]);
  page.unmount();
});

test('a flight that starts recording by itself leaves the first run on screen until it is finished', async () => {
  const flying = load('climb-by-itself');
  flying.setup!.stored = false;
  for (const leave of ['later', 'button'] as const) {
    const page = await identifiers();
    type(page, '#id-simbrief-in', 'example-pilot');
    const input = page.find('#id-simbrief-in');
    page.update(flying);
    assert.equal(page.find('#id-simbrief-in'), input);
    assert.equal(page.find<HTMLInputElement>('#id-simbrief-in').value, 'example-pilot');
    if (leave === 'later') await press(page, page.find('.wp-wizard__head a'));
    else {
      for (let i = 0; i < 3; i++) await press(page, page.button('Continue'));
      assert.equal(page.text('h1'), 'You are set');
      await press(page, page.button('Start a flight'));
    }
    assert.deepEqual(page.setupPosts.at(-1), ['done', { later: leave === 'later' }]);
    page.update(load('climb-by-itself'));
    assert.equal(page.all('.wp-wizard').length, 0);
    assert.ok(page.find('.wp-app main h1'));
    page.unmount();
  }
  // As after a reload of the page.
  const fresh = render(flying, { setup: loadSetup('identifier') });
  await tick();
  assert.equal(fresh.text('h1'), 'Welcome to wayPoint');
  fresh.unmount();
});

test('a refused SimBrief name does not block Finish later', async () => {
  const view = { ...loadSetup('identifier'), identifier: null, simbrief: 'none' as const, proof: null };
  const page = render(first(), {
    setup: view,
    postSetup: async (post) => {
      if (post[0] === 'simbrief') throw new Error('That is not a name.');
      return view;
    },
  });
  await tick();
  for (const name of ['Set up', 'Continue', 'Continue']) await press(page, page.button(name));
  page.setupPosts.length = 0;
  type(page, '#id-simbrief-in', 'nonsense');
  await press(page, page.button('Continue'));
  assert.equal(page.text('h1'), 'One short value');
  page.setupPosts.length = 0;
  await press(page, page.find('.wp-wizard__head a'));
  assert.deepEqual(page.setupPosts, [['simbrief', { value: 'nonsense', from: 'firstRun' }], ['done', { later: true }]]);
  page.unmount();
});

test('a new PIN field says 4 to 8 digits, also beside an error', async () => {
  const { page } = await pinStep();
  const field = () => page.find('#first-pin');
  assert.equal(page.text('#first-pin-help'), '4 to 8 digits.');
  assert.equal(field().getAttribute('aria-describedby'), 'first-pin-help');
  assert.equal(page.all('#first-pin-repeat-help').length, 0);
  assert.equal(page.text('.wp-wizard__lead'), 'Optional. With a PIN, wayPoint asks for it when it starts and after it locks.');
  type(page, '#first-pin', '12');
  await press(page, page.button('Continue'));
  assert.equal(field().getAttribute('aria-describedby'), 'first-pin-help first-pin-error');
  assert.equal(page.text('#first-pin-error'), 'Use 4 to 8 digits.');
  page.unmount();
});

/** The airline flight's identifiers step, on a core that keeps the site and the VATSIM ID. */
async function airline(refuse: string[] = []) {
  let view: SetupView = { ...loadSetup('vamsys-identifier-skipped'), airline: 'none', airlineSite: null, vatsim: 'none', vatsimId: null, simbrief: 'saved' };
  const page = render(first(), {
    setup: view,
    postSetup: async (post) => {
      if (refuse.includes(post[0])) throw new Error('That was refused.');
      if (post[0] === 'airline') view = { ...view, airline: 'saved', airlineSite: (post[1] as { value: string }).value };
      if (post[0] === 'airline/skip') view = { ...view, airline: 'skipped', airlineSite: null };
      return view;
    },
  });
  await tick();
  for (const name of ['Set up', 'Continue', 'Continue']) await press(page, page.button(name));
  page.setupPosts.length = 0;
  return page;
}

const toDone = async (page: Page) => {
  await press(page, page.button('Continue'));
  if (page.text('h1') === 'Protect wayPoint with a PIN') await press(page, page.button('Continue'));
  assert.equal(page.text('h1'), 'You are set');
};

test('Continue saves the airline site once and then moves on', async () => {
  const page = await airline();
  const heading = page.text('h1');
  type(page, '#id-airline-in', 'https://airline.example');
  await press(page, page.button('Continue'));
  assert.equal(page.text('h1'), heading);
  await toDone(page);
  assert.equal(page.setupPosts.filter((p) => p[0] === 'airline').length, 1);
  assert.match(page.text('.wp-card[aria-label="Your setup"]'), /airline\.example/);
  page.unmount();
});

test('a refused airline site keeps the step and the text', async () => {
  const page = await airline(['airline']);
  const heading = page.text('h1');
  type(page, '#id-airline-in', 'nonsense');
  for (let i = 0; i < 2; i++) await press(page, page.button('Continue'));
  assert.equal(page.text('h1'), heading);
  assert.match(page.text('.wp-banner'), /That was refused\./);
  assert.equal(page.find<HTMLInputElement>('#id-airline-in').value, 'nonsense');
  page.unmount();
});

test('a refused VATSIM ID stops Continue before the airline site', async () => {
  const page = await airline(['vatsim']);
  type(page, '#id-vatsim-in', '9000001');
  type(page, '#id-airline-in', 'https://airline.example');
  await press(page, page.button('Continue'));
  assert.deepEqual(page.setupPosts.map((p) => p[0]), ['vatsim']);
  page.unmount();
});

test('a skipped airline site is said on the step and on the done row', async () => {
  const page = await airline();
  await press(page, page.find('a[aria-label="Skip the airline site"]'));
  assert.match(page.text('[aria-labelledby="id-airline"] .wp-setup-id__skipped'), /^Skipped\./);
  await toDone(page);
  const row = page.all('.wp-list-row').find((r) => r.textContent!.includes('airline site'))!;
  assert.match(row.textContent!, /Skipped/);
  page.unmount();
});

test('the identifier step says where to find each value, with the official page', async () => {
  const page = await identifiers();
  const help = page.find<HTMLDetailsElement>('.wp-find-help[data-help="simbrief"]');
  assert.equal(help.querySelector('summary')!.textContent, 'Where do I find it?');
  assert.equal(help.querySelector('a')!.getAttribute('href'), 'https://dispatch.simbrief.com/account');
  page.unmount();
});
