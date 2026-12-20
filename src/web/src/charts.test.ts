// The Charts button: where it stands, and when it does not.
import assert from 'node:assert/strict';
import { after, test } from 'node:test';
import type { Snapshot } from './state.ts';
import { act, close, render, type Page } from './testing/dom.ts';
import { load, loadSetup, type Name } from './testing/snapshots.ts';

after(close);
const charts = (page: Page) => page.all('a').filter((a) => a.textContent === 'Charts');
const PAGE = 'https://charts.navigraph.com/flights/import?route=';

test('it is one plain link: in the header in flight, on the pass at the stand, on the ticket while Dispatch runs', () => {
  for (const [name, at, small] of [['vatsim-cruise', '.wp-flight-header__id', true], ['plan-taxi-out', '.wp-flight-header__id', true],
    ['starting-held-filing', '.fx-go__actions', false], ['vatsim-connected', '.fx-pass__head', true]] as [Name, string, boolean][]) {
    const page = render(load(name));
    const [link, ...more] = charts(page);
    assert.equal(more.length, 0, name);
    assert.ok(link.closest(at), name);
    assert.ok(link.getAttribute('href')!.startsWith(`${PAGE}XEXA%20`), name);
    assert.equal(link.getAttribute('target'), '_blank');
    assert.ok(link.classList.contains('wp-button--ghost') && link.classList.contains('wp-button--sm') === small, name);
    page.unmount();
  }
});

test('in the header it stands beside the network mark', () => {
  const page = render(load('vatsim-cruise'));
  assert.ok(charts(page)[0].previousElementSibling!.querySelector('.ol-net'));
  page.unmount();
});

test('without a link, with the switch off, without a plan and after the flight there is none, and no word about it', () => {
  const s = load('vatsim-cruise');
  const { charts: _, ...plan } = s.flight!.plan!;
  const none: Snapshot[] = [
    { ...s, flight: { ...s.flight!, plan } }, { ...s, setup: { ...s.setup, chartsButton: false } },
    load('cruise'), load('vatsim-on-stand'), load('starting-held-booking'),
  ];
  for (const [i, snapshot] of none.entries()) {
    const page = render(snapshot);
    assert.equal(/Charts|Navigraph/.test(page.text()), false, String(i));
    page.unmount();
  }
});

test('its switch is in Appearance, on by default', async () => {
  const view = loadSetup('connections');
  assert.equal(view.chartsButton, true);
  const page = render(load('start-empty'), { lock: { locked: false, pinSet: true, waitSeconds: 0, asksWaiting: 0 }, setup: view });
  const tick = () => act(async () => {});
  page.click(page.all('.wp-nav-rail a').find((a) => a.textContent === 'Settings')!);
  await tick();
  page.click(page.button('Show the Charts button'));
  await tick();
  assert.deepEqual(page.setupPosts, [['charts', { on: false }]]);
  page.unmount();
});
