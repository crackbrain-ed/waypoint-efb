import assert from 'node:assert/strict';
import { after, test } from 'node:test';
import type { SetupView } from './state.ts';
import { act, close, render, window, type Page } from './testing/dom.ts';
import { link, openAccount, openFlows } from './testing/flows.ts';
import { load, loadSetup } from './testing/snapshots.ts';

after(close);
const tick = () => act(async () => {});

async function save(answer: SetupView) {
  const page = render(load('start-empty'), { setup: loadSetup('connections'), postSetup: async () => answer });
  await openAccount(page, 'SimBrief');
  page.click(page.button('Change SimBrief'));
  const input = page.find<HTMLInputElement>('#simbrief-in');
  const set = Object.getOwnPropertyDescriptor(window.HTMLInputElement.prototype, 'value')!.set!;
  act(() => {
    set.call(input, 'other-pilot');
    input.dispatchEvent(new window.Event('input', { bubbles: true }));
  });
  page.click(page.button('Save'));
  await tick();
  return page;
}

for (const [what, answer, said] of [
  ['the latest plan there', loadSetup('connections'), /^Latest plan there/],
  ['that SimBrief does not know the name', { ...loadSetup('connections'), proof: null, proofProblem: "SimBrief doesn't know that name or pilot ID." },
    /doesn't know that name/],
] as const) {
  test(`after Save the line under the field shows ${what}`, async () => {
    const page = await save(answer);
    assert.equal(page.find<HTMLElement>('#simbrief-edit').hidden, false);
    assert.match(page.text('#simbrief-edit .wp-conn__proof'), said);
    page.unmount();
  });
}

test('Flows and back during a flight', async () => {
  const page = render(load('plan-picked'), { setup: loadSetup('connections') });
  await openAccount(page, 'SimBrief');
  assert.equal(page.text('h1'), 'Flows');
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
  page.click(page.button('Change SimBrief'));
  const input = page.find<HTMLInputElement>('#simbrief-in');
  const set = Object.getOwnPropertyDescriptor(window.HTMLInputElement.prototype, 'value')!.set!;
  act(() => {
    set.call(input, 'other-pilot');
    input.dispatchEvent(new window.Event('input', { bubbles: true }));
  });
  view = { ...view, identifier: 'third-pilot', version: 'v2' };
  page.click(page.button('Save'));
  await tick();
  assert.equal(input.value, 'other-pilot');
  assert.equal(page.text('.wp-conn__value'), 'third-pilot');
  page.click(page.button('Save'));
  await tick();
  assert.deepEqual(page.setupVersions, ['v1', 'v2']);
  assert.equal(input.value, '');
  page.unmount();
});

test('SimBrief asks for the Pilot ID or username, and has a switch for the press and one for the browser', async () => {
  for (const [name, on] of [['connections', 'false'], ['connections-make-plan', 'true']] as const) {
    const page = render(load('start-empty'), { setup: loadSetup(name) });
    await openAccount(page, 'SimBrief');
    assert.deepEqual(page.all('#simbrief-window [role="switch"]').map((s) => s.getAttribute('aria-checked')), [on, 'false'], name);
    page.click(page.all('#simbrief-window [role="switch"]')[0]);
    await tick();
    assert.deepEqual(page.setupPosts.at(-1), ['simbrief/make', { on: on === 'false' }]);
    page.click(page.all('#simbrief-window [role="switch"]')[1]);
    await tick();
    assert.deepEqual(page.setupPosts.at(-1), ['simbrief/browser', { on: true }]);
    assert.throws(() => page.button('Sign in to SimBrief'), name);
    assert.equal(page.find('label[for="simbrief-in"]').textContent, 'SimBrief Pilot ID or username');
    page.unmount();
  }
});

test('the vAMSYS account holds one switch with what it means for the account, and no sign-in', async () => {
  for (const on of [true, false]) {
    const page = render(load('start-empty'), { setup: { ...loadSetup('vamsys-connections'), bookForMe: on } });
    await openAccount(page, 'vAMSYS');
    const row = conn(page, 'vAMSYS airline site');
    const switches = [...row.querySelectorAll('[role="switch"]')];
    assert.deepEqual(switches.map((s) => s.getAttribute('aria-checked')), [String(on)]);
    assert.equal(page.text('#book-for-me-label'), 'Book for me in vAMSYS');
    assert.equal(page.text('#book-for-me-help'), BOOKS);
    assert.equal(signIn(row), undefined);
    page.click(switches[0] as HTMLElement);
    await tick();
    assert.deepEqual(page.setupPosts.at(-1), ['airline/window', { on: !on }]);
    page.unmount();
  }
  const none = render(load('start-empty'), { setup: { ...loadSetup('vamsys-connections'), airline: 'none', airlineSite: null } });
  await openAccount(none, 'vAMSYS');
  assert.equal(none.all('#book-for-me-label').length, 0);
  none.unmount();
});

const BOOKS = "wayPoint reads your airport and flights and books when you press Dispatch. vAMSYS's rules don't allow unauthorised automated access, and wayPoint has no approval from them yet, so your account could be affected.";

const conn = (page: Page, name: string) => page.all('.wp-conn').find((r) => r.querySelector('.wp-conn__name')!.textContent!.startsWith(name))!;
const signIn = (row: Element) => [...row.querySelectorAll('button')].find((b) => b.textContent === 'Sign in');

test('every account sheet is wide and puts each label before its field', async () => {
  for (const which of ['SimBrief', 'vAMSYS', 'VATSIM', 'vPilot', 'Flightradar24'] as const) {
    const page = render(load('start-empty'), { setup: loadSetup('connections') });
    if (which === 'vPilot' || which === 'Flightradar24') {
      await openFlows(page, which === 'vPilot' ? 'vAMSYS' : 'Free flight');
      page.click(page.button(which === 'vPilot' ? 'vPilot connect' : 'Flightradar24 account'));
      await tick();
    } else await openAccount(page, which);
    assert.ok(page.all('.wp-sheet.wp-sheet--wide').length === 1, `${which} sheet is wide`);
    for (const input of page.all('.wp-sheet--wide .wp-conn__edit-row > input')) {
      const row = input.parentElement!;
      const label = row.querySelector(`label[for="${input.id}"]`);
      assert.ok(label, `${which}: a label for ${input.id}`);
      assert.ok(label!.compareDocumentPosition(input) & 4, `${which}: label before field`);
    }
    page.unmount();
  }
});
