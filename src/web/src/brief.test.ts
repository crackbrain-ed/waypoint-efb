import assert from 'node:assert/strict';
import { after, test } from 'node:test';
import { act, close, render } from './testing/dom.ts';
import { load, loadDebrief, type Name } from './testing/snapshots.ts';
import { briefBox, lineIcon, warningSay } from './brief.ts';
import type { WarningAhead } from './state.ts';

after(close);
const lines = (page: ReturnType<typeof render>) => page.all('.ol-brief li').map((li) => li.textContent);

test('the flight brief stands in the place of Also, with the OFP as a plain link to SimBrief', () => {
  const page = render(load('vatsim-ready'));
  assert.deepEqual(page.all('.ol-box__title').map((t) => t.textContent)[0], 'Flight brief');
  assert.equal(page.all('[aria-label="Also"]').length, 0);
  assert.equal(lines(page)[0], 'Departure: light wind, light rain, good visibility.');
  const link = page.all('.ol-brief__go a')[0] as HTMLAnchorElement;
  assert.deepEqual([link.textContent, link.target, link.rel, new URL(link.href).host], ['Open the OFP', '_blank', 'noreferrer', 'www.simbrief.com']);
  page.unmount();
});

test('the arrival and the parked flight have their own box, taxi out and the climb none', () => {
  const title = (name: Name) => {
    const page = render(load(name));
    const said = page.all('.ol-box__title').map((t) => t.textContent).find((t) => / (brief|summary)$/.test(t!)) ?? null;
    page.unmount();
    return said;
  };
  assert.deepEqual((['vatsim-descent', 'vatsim-approach', 'vatsim-on-stand', 'vatsim-taxi-out', 'vatsim-climb', 'vatsim-cruise'] as Name[]).map(title),
    ['Arrival brief', 'Arrival brief', 'Flight summary', null, null, null]);
});

test('more warnings than two are a press away', async () => {
  const s = load('vatsim-ready');
  s.flight!.brief!.lines.find((l) => l.id === 'warnings')!.more = ['Thunderstorms near XAAAF, about 10:40Z, up to FL350.', 'Severe turbulence near XAAAG, about 10:45Z.'];
  const page = render(s);
  const held = lines(page).length;
  const button = page.all('.ol-brief__go button')[0];
  assert.deepEqual([button.textContent, button.getAttribute('aria-expanded')], ['2 more warnings on your route', 'false']);
  await act(async () => { page.click(button); });
  assert.equal(lines(page).length, held + 2);
  assert.equal(page.all('.ol-brief__go button')[0].getAttribute('aria-expanded'), 'true');
  page.unmount();
});

test('as figures the same box has rows, storms stay amber, and at the stand they are the figures that stood there', () => {
  const arrival = load('vatsim-descent');
  arrival.setup.briefFigures = true;
  const a = briefBox(arrival, [])!;
  assert.equal(a.lines, null);
  assert.deepEqual(a.rows.map((r) => [r.label, r.value, r.state, !!r.warn])[0], ['Thunderstorms', 'At times, 10 to 12Z', undefined, true]);
  assert.deepEqual(a.rows.filter((r) => r.state === 'plan').map((r) => r.label), ['Landing fuel']);
  assert.ok(a.foot);
  const stand = load('vatsim-ready');
  stand.setup.briefFigures = true;
  const also = [{ key: 'trip', icon: 'fuel', label: 'Trip fuel', value: '2,700 kg' }];
  // The page's own first, then what they don't hold, with where that comes from.
  const full = briefBox(stand, also)!;
  assert.deepEqual([full.rows[0], full.rows.slice(1).map((r) => [r.icon, r.label, r.warn])], [also[0],
    [['turbulence', 'Severe turbulence', true], ['storm', 'Thunderstorms', true], ['storm', 'Thunderstorms at XEXB', true]]]);
  assert.ok(full.foot);
  stand.flight!.brief!.rows = [];
  assert.deepEqual([briefBox(stand, also)!.rows, briefBox(stand, also)!.foot], [also, null]);
  // Nothing to show as figures: the lines stay.
  assert.ok(briefBox(stand, [])!.lines);
});

test('Text or Figures is one setting, saved by the core over the version it holds', async () => {
  const page = render(load('vatsim-cruise'), { setup: { version: 'v7' } as never, postSetup: () => Promise.resolve({} as never) });
  page.click(page.button('More'));
  const [text, figures] = page.all('.ol-more__set [role="radio"]');
  assert.deepEqual([text.getAttribute('aria-checked'), figures.getAttribute('aria-checked')], ['true', 'false']);
  await act(async () => { page.click(text); page.click(figures); });
  assert.deepEqual([page.setupPosts, page.setupVersions], [[['briefing', { on: true }]], ['v7']]);
  assert.equal(page.all('#more')[0].hidden, false, 'the menu stays open');
  page.unmount();
});

test('a setting that could not be saved says so in the menu', async () => {
  const page = render(load('vatsim-cruise'), { setup: { version: 'v7' } as never, postSetup: () => Promise.reject(new Error('Your setup changed meanwhile.')) });
  page.click(page.button('More'));
  await act(async () => { page.click(page.all('.ol-more__set [role="radio"]')[1]); });
  assert.equal(page.all('.ol-more__menu [role="alert"]')[0].textContent, 'Your setup changed meanwhile.');
  assert.equal(page.all('.ol-more__set [role="radio"]')[0].getAttribute('aria-checked'), 'true');
  page.unmount();
});

test('the warning in cruise stands once beside the title and as a stretch of the route, in both settings', () => {
  for (const figures of [false, true]) {
    const s = load('vatsim-cruise');
    s.setup.briefFigures = figures;
    const page = render(s);
    assert.equal(page.all('.ol-open__say[data-warn]').length, 1);
    assert.equal(page.all('.ol-g-warn').length, 1);
    assert.match(page.all('.ol-instr__svg')[0].getAttribute('aria-label')!, /Severe turbulence warned around XAAAC\./);
    page.unmount();
  }
  const s = load('vatsim-cruise');
  s.flight!.warning = null;
  s.flight!.sector!.warnings = [];
  const page = render(s);
  assert.equal(page.all('[data-warn], .ol-g-warn').length, 0);
  page.unmount();
});

test('the words of the warning change in steps of five minutes', () => {
  const w = (more: Partial<WarningAhead>): WarningAhead => ({ kind: 'turbulence', near: 'XAAAC', fromNm: 225, toNm: 300, text: '', ...more });
  assert.equal(warningSay(w({}), 450), 'Severe turbulence near XAAAC in about 30 min.');
  assert.equal(warningSay(w({ fromNm: 215 }), 450), 'Severe turbulence near XAAAC in about 30 min.');
  assert.equal(warningSay(w({ fromNm: 4 }), 450), 'Severe turbulence near XAAAC in about 5 min.');
  assert.equal(warningSay(w({ fromNm: 0, kind: 'storms' }), 450), 'Thunderstorms warned here near XAAAC.');
  assert.equal(warningSay(w({ near: null }), null), 'Severe turbulence ahead.');
});

test('a line has the icon of what it tells', () => {
  const line = (id: string, strong: string | null, warn = !!strong) => lineIcon({ id, text: '', before: null, strong, warn });
  assert.deepEqual([line('warnings', 'Severe turbulence'), line('warnings', 'Thunderstorms'), line('arrival', 'thunderstorms possible'), line('arrival', null), line('unread', null)],
    ['turbulence', 'storm', 'storm', 'cloud', 'unknown']);
});

test('the debrief says the summary under its answer, without the landing it has told already', async () => {
  const debrief = loadDebrief('example-vatsim');
  assert.equal(debrief.summary!.lines[0].id, 'landing');
  for (const figures of [false, true]) {
    const s = load('vatsim-on-stand');
    s.setup.briefFigures = figures;
    const page = render(s, { debrief: () => Promise.resolve(debrief) });
    await act(async () => { page.click(page.button('Open the debrief')); });
    assert.deepEqual(lines(page), debrief.summary!.lines.filter((l) => (figures ? l.id === 'turbulence' || l.id === 'storms' : l.id !== 'landing')).map((l) => l.text));
    page.unmount();
  }
});
