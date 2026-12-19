// The start order on Flows: two captions, moves by button, and the way back to the suggested order.
import assert from 'node:assert/strict';
import { after, test } from 'node:test';
import type { SetupView } from './state.ts';
import { act, close, document, render, type Page } from './testing/dom.ts';
import { openFlows } from './testing/flows.ts';
import { load, loadSetup } from './testing/snapshots.ts';

after(close);
const tick = () => act(async () => {});
/** The list as it reads: captions in brackets, the lines by name. */
const list = (page: Page) => page.all('.wp-flow-steps > li').map((li) =>
  (li.classList.contains('wp-flow-cap') ? `[${li.textContent}]` : li.querySelector('.wp-flow-step__name')!.textContent!));
const moves = (page: Page) => page.all('.wp-flow-step__move button') as HTMLButtonElement[];

/** What the core answers to a move: the two lines change places, and the moved one its side when it passes MSFS. */
const moved = (view: SetupView, id: string, up: boolean): SetupView => {
  const lines = view.flows!.vamsysVatsim.map((l) => ({ ...l }));
  const placed = lines.map((l, i) => ({ l, i })).filter((x) => x.l.place);
  const at = placed.findIndex((x) => x.l.id === id);
  const over = placed[at + (up ? -1 : 1)];
  if (over.l.place === 'sim') {
    const line = placed[at].l;
    line.place = up ? 'before' : 'after';
    lines.splice(placed[at].i, 1);
    lines.splice(lines.findIndex((l) => l.place === 'sim') + (up ? 0 : 1), 0, line);
  } else [lines[placed[at].i], lines[over.i]] = [over.l, placed[at].l];
  return { ...view, suggestedOrder: false, version: `${view.version}+`, flows: { ...view.flows, vamsysVatsim: lines } };
};

async function flows(view = loadSetup('apps')) {
  let held = view;
  const page = render(load('start-empty'), {
    setup: () => held,
    postSetup: async (post) => {
      if (post[0] === 'flows/move') held = moved(held, post[1].id, post[1].up);
      if (post[0] === 'flows/suggested') held = view;
      return held;
    },
  });
  await openFlows(page);
  return page;
}

test('the programs stand in the order they start, under what starts before MSFS and what starts after it is ready', async () => {
  const page = await flows();
  const names = list(page);
  const before = names.indexOf('[Before MSFS]');
  const afterIt = names.indexOf('[After MSFS is ready]');
  assert.equal(names[before + 1], 'Active Sky');
  assert.ok(names.slice(before, afterIt).includes('Volanta'));
  assert.match(names[afterIt + 1], /REX Atmos Core/);
  assert.equal(names.filter((n) => n.startsWith('[')).length, 2);
  // Only the programs of the order have the buttons: not a booking, a plan, the filing, MSFS or GSX.
  for (const li of page.all('.wp-flow-steps > li.wp-flow-step')) {
    const name = li.querySelector('.wp-flow-step__name')!.textContent!;
    if (/SimBrief|VATSIM|MSFS|GSX/.test(name)) assert.equal(li.querySelectorAll('.wp-flow-step__move button').length, 0, name);
  }
  assert.match(page.text('.wp-flow-foot'), /This is the order wayPoint suggests\./);
  assert.equal(page.all('button').some((b) => b.textContent === 'Use the suggested order'), false);
  page.unmount();
});

test('a press moves a program one place, over MSFS it changes sides, and the focus goes with it', async () => {
  const page = await flows();
  assert.ok(page.button('Move Active Sky up').disabled);
  page.click(page.button('Move Active Sky down'));
  await tick();
  assert.deepEqual(page.setupPosts.at(-1), ['flows/move', { scenario: 'vamsysVatsim', id: 'activeSky', up: false }]);
  const names = list(page);
  assert.equal(names[names.indexOf('[Before MSFS]') + 1], 'Volanta');
  assert.equal(document.activeElement, page.button('Move Active Sky down'));
  // The way over MSFS is said on the button.
  const over = moves(page).find((b) => /REX Atmos Core before MSFS$/.test(b.getAttribute('aria-label')!))!;
  page.click(over);
  await tick();
  assert.deepEqual(page.setupPosts.at(-1), ['flows/move', { scenario: 'vamsysVatsim', id: 'rex-atmos-core', up: true }]);
  const now = list(page);
  assert.ok(now.findIndex((n) => /REX Atmos Core/.test(n)) < now.findIndex((n) => /MSFS 2024/.test(n)));
  assert.match(page.text('.wp-flow-foot'), /This is your own order\./);
  page.click(page.button('Use the suggested order'));
  await tick();
  assert.deepEqual(page.setupPosts.at(-1), ['flows/suggested']);
  assert.match(page.text('.wp-flow-foot'), /This is the order wayPoint suggests\./);
  page.unmount();
});

test('on a phone the order is read, not changed', async () => {
  const view = loadSetup('apps');
  const page = await flows({ ...view, apps: { ...view.apps!, canChange: false } });
  assert.ok(list(page).includes('[After MSFS is ready]'));
  assert.equal(moves(page).length, 0);
  assert.equal(page.text('.wp-flow-foot'), 'The start order can be changed only on the PC.');
  page.unmount();
});
