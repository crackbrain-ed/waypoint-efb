// The pages of the two questions about the evening: the two parts of Evenings, the way to a flight, and names from outside as text.
import assert from 'node:assert/strict';
import { after, afterEach, test } from 'node:test';
import { eveningsViews, eveningCases } from '../../testing/eveningsViews.ts';
import { atcCases } from '../../testing/atcViews.ts';
import { openTwo } from '../../testing/eveningPages.ts';
import { settle } from '../../testing/logbook.ts';
import { openEvenings } from '../../testing/openBook.ts';
import { close, window } from '../../testing/dom.ts';

after(close);
afterEach(() => window.history.replaceState(null, '', '/'));

test('E8.1b: the page draws the steps and the evenings as Evenings does, and a point opens its flight', async () => {
  const tab = await openEvenings(eveningsViews.services()), parts = ['ev.steps', 'ev.bars'].map((id) => tab.page.text(`[data-v="${id}"]`));
  tab.end();
  const { page, end } = await openTwo(eveningCases.evening(), { flightPage: () => new Promise<never>(() => {}) });
  assert.deepEqual(['ev.steps', 'ev.bars'].map((id) => page.text(`[data-v="${id}"]`)), parts);
  page.click(page.find('[data-press="ev.dots.open"]'));
  await settle();
  assert.equal(new URLSearchParams(window.location.search).get('flight'), eveningCases.evening().insights.logbook[0].id);
  end();
});

test('a position is text and nothing else', async () => {
  const one = atcCases.atc(), name = '<img src=x onerror=alert(1)>';
  one.given.page!.positions[0].name = name;
  const { page, end } = await openTwo(one);
  assert.equal(page.all('[data-v="ins.atc.positions"] img').length, 0);
  assert.ok(page.text('[data-v="ins.atc.positions"]').includes(name));
  end();
});
