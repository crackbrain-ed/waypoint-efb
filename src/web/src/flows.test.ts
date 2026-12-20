import assert from 'node:assert/strict';
import { after, test } from 'node:test';
import type { SetupView } from './state.ts';
import { act, close, render, window, type Page } from './testing/dom.ts';
import { link, openFlows } from './testing/flows.ts';
import { load, loadSetup } from './testing/snapshots.ts';

after(close);
const tick = () => act(async () => {});
const steps = (page: Page) => page.all('.wp-flow-step__name').map((e) => e.textContent);

test('the two switches pick the flow that is listed, with a flight open too', async () => {
  for (const name of ['start-empty', 'plan-picked'] as const) {
    const page = render(load(name), { setup: loadSetup('connections') });
    await openFlows(page, 'Free flight');
    assert.deepEqual(steps(page), ['Active Sky', 'MSFS 2024', 'Flightradar24'], name);
    await openFlows(page, 'vAMSYS');
    assert.deepEqual(steps(page).slice(0, 3), ['vAMSYS', 'SimBrief', 'VATSIM'], name);
    page.click(page.button('Offline'));
    assert.ok(!steps(page).includes('VATSIM'), name);
    page.unmount();
  }
});

test('a step\'s switch posts the press that step stands for', async () => {
  const view: SetupView = loadSetup('connections');
  const page = render(load('start-empty'), { setup: view, postSetup: async () => view });
  await openFlows(page);
  for (const line of view.flows!.vamsysVatsim.filter((l) => l.control?.kind === 'switch' && l.control.enabled)) {
    page.click(page.find(`.wp-switch[aria-label="${line.name}"]`));
    await tick();
    const on = !line.control!.on;
    assert.deepEqual(page.setupPosts.at(-1), line.id === 'pegasus' ? ['pegasus', { on }] : line.id === 'report' ? ['pegasus/submit', { on }]
      : ['starting/tool', { id: line.id, start: on }], line.id);
  }
  page.unmount();
});

test('the flight report is off limits while Pegasus is left to the pilot', async () => {
  const view: SetupView = loadSetup('connections');
  view.flows!.vamsysVatsim.find((l) => l.id === 'report')!.control!.enabled = false;
  const page = render(load('start-empty'), { setup: view });
  await openFlows(page);
  assert.equal(page.find<HTMLButtonElement>('.wp-switch[aria-label="Flight report"]').disabled, true);
  page.unmount();
});

test('with a flight open the bar leads back to it', async () => {
  const page = render(load('plan-picked'), { setup: loadSetup('connections') });
  page.click(link(page, 'Flows'));
  await tick();
  page.click(page.button('Open Fly'));
  assert.match(page.text('h1'), /^Load the XTWN at XEXA/);
  page.unmount();
});

function type(page: Page, selector: string, value: string) {
  const input = page.find<HTMLInputElement>(selector);
  act(() => {
    Object.getOwnPropertyDescriptor(window.HTMLInputElement.prototype, 'value')!.set!.call(input, value);
    input.dispatchEvent(new window.Event('input', { bubbles: true }));
  });
}

const account = (over: Partial<NonNullable<SetupView['realWorld']>> = {}): NonNullable<SetupView['realWorld']> => ({
  hasKey: false, last4: null, ceiling: 2000, monthUsed: null, left: null, fr24Last30Days: null, usageReadAt: null, source: 'adsblol', ...over,
});

const withAccount = (real?: NonNullable<SetupView['realWorld']>): SetupView => ({ ...loadSetup('connections'), realWorld: real });

async function openFr24(page: Page) {
  await openFlows(page, 'Free flight');
  page.click(page.button('Flightradar24 account'));
  await tick();
}

test('the Flightradar24 line is the last of every flow and reads Not added while there is no key', async () => {
  const view = loadSetup('connections');
  for (const lines of Object.values(view.flows!)) assert.equal(lines.at(-1)!.id, 'fr24');
  const page = render(load('start-empty'), { setup: view });
  await openFlows(page, 'Free flight');
  assert.deepEqual(steps(page).slice(-1), ['Flightradar24']);
  assert.equal(page.all('.wp-flow-step__state').at(-1)!.textContent, 'Not added · adsb.lol used');
  page.unmount();
});

test('with a key the line reads the last four and the sheet shows the credits left and the 30-day count', async () => {
  const view = withAccount(account({ hasKey: true, last4: 'WXYZ', monthUsed: 60, left: 1940, fr24Last30Days: 60 }));
  view.flows!.justFly.find((l) => l.id === 'fr24')!.state = 'account';
  const page = render(load('start-empty'), { setup: view, postSetup: async () => view });
  await openFr24(page);
  assert.equal(page.all('.wp-flow-step__state').at(-1)!.textContent, 'Key …WXYZ');
  assert.match(page.text('#fr24-left'), /Credits left this month: 1,940 of your 2,000/);
  assert.match(page.text('#fr24-last30'), /Flightradar24 counts 60 credits used in the last 30 days/);
  assert.equal(page.all('#fr24-in').length, 0, 'no field to type a token while one is saved');
  page.unmount();
});

test('an unread usage count says so', async () => {
  const view = withAccount(account({ hasKey: true, last4: 'WXYZ' }));
  const page = render(load('start-empty'), { setup: view, postSetup: async () => view });
  await openFr24(page);
  assert.match(page.text('#fr24-last30'), /Credits used in the last 30 days: not read from Flightradar24$/);
  page.unmount();
});

test('the sheet reads the usage when it opens, and adding a key posts the token once and clears the field', async () => {
  const view = withAccount(account());
  const page = render(load('start-empty'), { setup: view, postSetup: async () => view });
  await openFr24(page);
  assert.deepEqual(page.setupPosts.map((p) => p[0]), ['fr24/usage']);
  assert.equal(page.find<HTMLInputElement>('#fr24-in').type, 'password');
  type(page, '#fr24-in', 'tok-abcdefghijklmnop-WXYZ');
  page.click(page.button('Add key'));
  await tick();
  assert.deepEqual(page.setupPosts.at(-1), ['fr24', { token: 'tok-abcdefghijklmnop-WXYZ' }]);
  assert.equal(page.find<HTMLInputElement>('#fr24-in').value, '');
  page.unmount();
});

test('a refused key shows the core\'s sentence and the field is clear', async () => {
  const view = withAccount(account());
  const page = render(load('start-empty'), {
    setup: view,
    postSetup: async (post) => {
      if (post[0] === 'fr24') throw new Error('Flightradar24 did not accept this token. Nothing was saved.');
      return view;
    },
  });
  await openFr24(page);
  type(page, '#fr24-in', 'tok-abcdefghijklmnop-BAD1');
  page.click(page.button('Add key'));
  await tick();
  assert.match(page.text('.wp-banner'), /did not accept this token\. Nothing was saved\./);
  assert.equal(page.find<HTMLInputElement>('#fr24-in').value, '');
  page.unmount();
});

test('Remove key posts the removal', async () => {
  const view = withAccount(account({ hasKey: true, last4: 'WXYZ' }));
  const page = render(load('start-empty'), { setup: view, postSetup: async () => view });
  await openFr24(page);
  page.click(page.button('Remove the Flightradar24 key'));
  await tick();
  assert.deepEqual(page.setupPosts.at(-1), ['fr24/remove']);
  page.unmount();
});

test('the ceiling is saved as a whole number, and one outside the range is not even sent', async () => {
  const view = withAccount(account());
  const page = render(load('start-empty'), { setup: view, postSetup: async () => view });
  await openFr24(page);
  type(page, '#fr24-ceiling-in', '2.5');
  page.click(page.find('#fr24-ceiling .wp-button'));
  await tick();
  assert.match(page.text('#fr24-ceiling-bad'), /Choose a whole number of credits from 0 to 100,000\./);
  type(page, '#fr24-ceiling-in', '100001');
  page.click(page.find('#fr24-ceiling .wp-button'));
  await tick();
  assert.ok(!page.setupPosts.some((p) => p[0] === 'fr24-ceiling'));
  type(page, '#fr24-ceiling-in', '500');
  page.click(page.find('#fr24-ceiling .wp-button'));
  await tick();
  assert.deepEqual(page.setupPosts.at(-1), ['fr24-ceiling', { ceiling: 500 }]);
  page.unmount();
});

test('a refusal of the ceiling by the core is shown as it says it', async () => {
  const view = withAccount(account());
  const page = render(load('start-empty'), {
    setup: view,
    postSetup: async (post) => {
      if (post[0] === 'fr24-ceiling') throw new Error('Your setup has changed since this page showed it. Nothing was saved: check it and try again.');
      return view;
    },
  });
  await openFr24(page);
  type(page, '#fr24-ceiling-in', '500');
  page.click(page.find('#fr24-ceiling .wp-button'));
  await tick();
  assert.match(page.text('.wp-banner'), /setup has changed/);
  page.unmount();
});
