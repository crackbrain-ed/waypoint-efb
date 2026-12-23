import assert from 'node:assert/strict';
import { after, test } from 'node:test';
import type { SetupView } from './state.ts';
import { act, close, render } from './testing/dom.ts';
import { field, input, lineOf, link, openAccount, openFlows, openPlugin, type } from './testing/flows.ts';
import { load, loadSetup } from './testing/snapshots.ts';

after(close);
const tick = () => act(async () => {});
const NAME = 'SimBrief Pilot ID or username';

for (const [what, answer, said] of [
  ['the latest plan there', loadSetup('connections'), /^Latest plan there/],
  ['that SimBrief does not know the name', { ...loadSetup('connections'), proof: null, proofProblem: "SimBrief doesn't know that name or pilot ID." },
    /doesn't know that name/],
] as const) {
  test(`after Save the line under the field shows ${what}`, async () => {
    const page = render(load('start-empty'), { setup: loadSetup('connections'), postSetup: async () => answer });
    await openAccount(page, 'SimBrief');
    type(input(page, NAME), 'other-pilot');
    page.click(page.button(`Save: ${NAME}`));
    await tick();
    assert.match(field(page, NAME).querySelector('.wp-field__help')!.textContent!, said);
    page.unmount();
  });
}

test('Flows and back during a flight', async () => {
  const page = render(load('plan-picked'), { setup: loadSetup('connections') });
  await openFlows(page);
  assert.equal(page.text('h1'), 'Flows');
  await openAccount(page, 'SimBrief');
  page.click(link(page, 'Fly'));
  assert.match(page.text('h1'), /^Load the XTWN at XEXA/);
  page.unmount();
});

test('a refused Save keeps the typed name and the next Save uses the new version', async () => {
  let view: SetupView = { ...loadSetup('connections'), version: 'v1' };
  const page = render(load('start-empty'), {
    setup: () => view,
    postSetup: async (_, version) => {
      if (version !== view.version) throw new Error('Your setup has changed.');
      return view;
    },
  });
  await openAccount(page, 'SimBrief');
  type(input(page, NAME), 'other-pilot');
  view = { ...view, identifier: 'third-pilot', version: 'v2' };
  page.click(page.button(`Save: ${NAME}`));
  await tick();
  assert.equal(input(page, NAME).value, 'other-pilot');
  assert.equal(field(page, NAME).querySelector('.wp-field__error')!.textContent, 'Your setup has changed.');
  page.click(page.button(`Save: ${NAME}`));
  await tick();
  assert.deepEqual(page.setupVersions, ['v1', 'v2']);
  // What the core holds, not what was typed.
  assert.equal(input(page, NAME).value, 'third-pilot');
  page.unmount();
});

test('SimBrief has a switch for the browser in its row, and one for the press on its line', async () => {
  for (const [name, on] of [['connections', 'false'], ['connections-make-plan', 'true']] as const) {
    const page = render(load('start-empty'), { setup: loadSetup(name) });
    await openFlows(page, 'SimBrief');
    const press = lineOf(page, 'SimBrief').querySelector('[role="switch"]')!;
    assert.equal(press.getAttribute('aria-checked'), on, name);
    page.click(press);
    await tick();
    assert.deepEqual(page.setupPosts.at(-1), ['simbrief/make', { on: on === 'false' }]);
    await openPlugin(page, 'SimBrief');
    const switches = page.all('.wp-flow-step__panel [role="switch"]');
    assert.deepEqual(switches.map((s) => s.getAttribute('aria-checked')), ['false'], name);
    page.click(switches[0]);
    await tick();
    assert.deepEqual(page.setupPosts.at(-1), ['simbrief/browser', { on: true }]);
    assert.throws(() => page.button('Sign in to SimBrief'), name);
    page.unmount();
  }
});

test('while SimBrief opens in the browser the press on its line is off and stands still; an airline flight has none', async () => {
  const own = render(load('start-empty'), { setup: { ...loadSetup('connections-make-plan'), simBriefInBrowser: true } });
  await openFlows(own, 'SimBrief');
  const press = lineOf(own, 'SimBrief').querySelector<HTMLButtonElement>('[role="switch"]')!;
  assert.deepEqual([press.disabled, press.getAttribute('aria-checked')], [true, 'false']);
  await openPlugin(own, 'SimBrief');
  assert.match(own.text('.wp-flow-step__panel'), /Generate the plan for me: Off/);
  await openFlows(own, 'vAMSYS');
  assert.equal(lineOf(own, 'SimBrief').querySelectorAll('[role="switch"], .wp-tip').length, 0);
  own.unmount();
});

const BOOKS = "wayPoint reads your airport and flights and books when you press Dispatch. vAMSYS's rules don't allow unauthorised automated access, and wayPoint has no approval from them yet, so your account could be affected.";

test('the vAMSYS line opens on one switch with what it means for the account, and no sign-in', async () => {
  for (const on of [true, false]) {
    const page = render(load('start-empty'), { setup: { ...loadSetup('vamsys-connections'), bookForMe: on } });
    await openFlows(page);
    page.click(page.button('Change vAMSYS'));
    const row = lineOf(page, 'vAMSYS');
    const switches = [...row.querySelectorAll('[role="switch"]')];
    assert.deepEqual(switches.map((s) => s.getAttribute('aria-checked')), [String(on)]);
    assert.equal(page.text('#book-for-me-label'), 'Book for me in vAMSYS');
    assert.equal(page.text('#book-for-me-help'), BOOKS);
    assert.equal(page.text('.wp-flow-step__panel .wp-conn__quiet'), "Off, you pick the flight and book it yourself, in wayPoint's window.");
    assert.equal([...row.querySelectorAll('button')].find((b) => b.textContent === 'Sign in'), undefined);
    page.click(switches[0]);
    await tick();
    assert.deepEqual(page.setupPosts.at(-1), ['airline/window', { on: !on }]);
    page.unmount();
  }
  const none = render(load('start-empty'), { setup: { ...loadSetup('vamsys-connections'), airline: 'none', airlineSite: null } });
  await openFlows(none);
  assert.throws(() => none.button('Change vAMSYS'));
  none.unmount();
});

test('every row of an account puts each label before its field', async () => {
  let fields = 0;
  for (const which of ['SimBrief', 'vAMSYS', 'VATSIM', 'Flightradar24'] as const) {
    const page = render(load('start-empty'), { setup: loadSetup('connections') });
    await openPlugin(page, which);
    for (const input of page.all('.wp-flow-step__panel input')) {
      const label = input.closest('.wp-field')!.querySelector(`label[for="${input.id}"]`);
      assert.ok(label, `${which}: a label for ${input.id}`);
      assert.ok(label!.compareDocumentPosition(input) & 4, `${which}: label before field`);
      fields++;
    }
    page.unmount();
  }
  assert.equal(fields, 5);
});
