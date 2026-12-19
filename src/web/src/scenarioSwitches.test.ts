import assert from 'node:assert/strict';
import { after, test } from 'node:test';
import { network } from './testing/airports.ts';
import { close, render, type Page } from './testing/dom.ts';
import { load } from './testing/snapshots.ts';
import { scenarioFor, switchesOf, type FlightKind } from './viewModel.ts';

after(close);
const checked = (page: Page) => page.all('.wp-segmented [role="radio"][aria-checked="true"]').map((r) => r.textContent);
/** What Fly's cards have chosen: the kind, and the network on its card. */
const cards = (page: Page) => [page.find('.fx-card__pick[aria-checked="true"]').getAttribute('aria-label'), page.text('.fx-card[data-chosen] .wp-segmented [aria-checked="true"]')];

test('the two switches name every scenario and no other', () => {
  const all = (['airline', 'simbrief', 'free'] as FlightKind[]).flatMap((kind) => [true, false].map((online) => scenarioFor(kind, online)));
  assert.deepEqual([...new Set(all)], ['vamsysVatsim', 'vamsysOffline', 'simbriefVatsim', 'simbriefOffline', 'justFly']);
  for (const id of all) assert.equal(scenarioFor(switchesOf(id).kind, switchesOf(id).online), id);
});

test('Flows and Fly have the same two switches, each with its own choice: a free flight hides the network and remembers it', () => {
  const snapshot = load('start-empty');
  snapshot.setup = { ...snapshot.setup, simbrief: 'saved' };
  const page = render(snapshot);
  network(page, 'SimBrief', 'Offline');
  assert.deepEqual(cards(page), ['SimBrief', 'Offline']);
  page.click(page.all('.wp-nav-rail__item').find((a) => a.textContent === 'Flows')!);
  page.click(page.button('SimBrief'));
  page.click(page.button('VATSIM'));
  page.click(page.button('Free flight'));
  assert.equal(page.all('[aria-label="Network"]').length, 0);
  page.click(page.button('vAMSYS'));
  assert.deepEqual(checked(page), ['vAMSYS', 'VATSIM']);
  page.click(page.all('.wp-nav-rail__item').find((a) => a.textContent === 'Fly')!);
  // Looking at another flow changes nothing of the flight being made.
  assert.deepEqual(cards(page), ['SimBrief', 'Offline']);
  page.unmount();
});
