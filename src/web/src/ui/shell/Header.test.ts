import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { test } from 'node:test';
import { click, createElement as h, draw, part } from '../../testing/ui.ts';

const Header = await part('shell/Header');

test('callsign, route, online state, airline, ways out and clock, in this order, each with its id', () => {
  const { find } = draw(h(Header, { callsign: 'XAMPLE1', route: 'XEXA to XEXB', net: h('i', null, 'Online'), meta: 'Example Air, XTWN', clock: '09:50Z', more: h('u', null, 'More'), outs: [{ text: 'Charts', press: 'out.charts', outside: 'Opens it', onPress: () => {} }] }));
  assert.equal(find('header').textContent, 'XAMPLE1XEXA to XEXBOnlineExample Air, XTWNChartsMore09:50Z');
  assert.deepEqual([...find('header').querySelectorAll<HTMLElement>('[data-v]')].map((e) => e.dataset.v), ['head.callsign', 'head.route', 'head.meta', 'head.clock']);
});

test('before a flight there is only the clock; an old one is muted, and none is not made up', () => {
  const { find, place, again } = draw(h(Header, { clock: '09:50Z' }));
  assert.equal(find('header').textContent, '09:50Z');
  assert.equal(place.querySelectorAll('[data-v]').length, 1);
  assert.equal(find('.wl-header__clock').dataset.state, undefined);
  again(h(Header, { clock: '09:50Z', old: true }));
  assert.equal(find('.wl-header__clock').dataset.state, 'stale');
  again(h(Header, {}));
  assert.equal(find('header').textContent, '');
});

test('the clock is not read out at each minute', () => {
  const clock = draw(h(Header, { clock: '09:50Z' })).find('.wl-header__clock');
  assert.equal(clock.closest('[aria-live], [role="status"], [role="timer"], time'), null);
});

test('a way out is a press, or a plain link to an address of the web and to nothing else', () => {
  let told = 0;
  const { find, place, again } = draw(h(Header, { outs: [{ text: 'Radar', press: 'out.radar', outside: 'Opens the radar', onPress: () => { told++; } }] }));
  const word = (at: string) => find(`[data-press="${at}"] svg[role="img"]`).getAttribute('aria-label');
  assert.equal(word('out.radar'), 'Opens the radar');
  click(find('[data-press="out.radar"]'));
  assert.equal(told, 1);
  again(h(Header, { outs: [{ text: 'Charts', press: 'out.charts', outside: 'Opens the charts', href: 'https://example.test/route' }] }));
  const link = find<HTMLAnchorElement>('a[data-press="out.charts"]');
  assert.deepEqual([link.getAttribute('href'), link.target, link.rel, link.textContent], ['https://example.test/route', '_blank', 'noreferrer', 'Charts']);
  assert.ok(link.querySelector('use[href="#wl-i-external"]'));
  assert.equal(word('out.charts'), 'Opens the charts');
  for (const href of ['javascript:alert(1)', 'data:text/html,x', '//example.test', '/api/x', 'http://example.test']) {
    again(h(Header, { outs: [{ text: 'Charts', press: 'out.charts', outside: 'Opens the charts', href }] }));
    assert.equal(place.querySelector('a'), null, href);
  }
});

test('risk 3: a long airline is cut, and nothing else of the line gives way on a wide window', () => {
  const css = readFileSync(new URL('../../../../../design-system/line/components/header.css', import.meta.url), 'utf8'), wide = css.slice(0, css.indexOf('@media (max-width: 700px)'));
  assert.match(wide, /\.wl-header \{ display: flex;[^}]*white-space: nowrap/);
  assert.deepEqual([...wide.matchAll(/^ *\.(\S+) \{[^}]*text-overflow: ellipsis/gm)].map((m) => m[1]), ['wl-header__meta']);
  assert.match(wide, /__meta \{ overflow: hidden; min-width: 0/);
});

test('markup in a callsign or an airline is only text', () => {
  const words = '<img src="x" onerror="alert(1)">', { place } = draw(h(Header, { callsign: words, meta: words }));
  assert.equal(place.querySelector('img'), null);
  assert.equal(place.textContent, words + words);
});
