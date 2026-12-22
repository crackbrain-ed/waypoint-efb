// The weather box in words: one test per part of a report, with its METAR beside it, and outside text that stays text.
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { after, test } from 'node:test';
import type { AirportWeather, WeatherReport, WeatherTrend } from './state.ts';
import { legWeather, ticketWeather } from './flightPage.ts';
import { openLeg } from './openLeg.ts';
import { close, render } from './testing/dom.ts';
import { frame } from './testing/skeleton.ts';
import { load, names } from './testing/snapshots.ts';
import { codeWords, weatherCard, type WeatherRow } from './weatherWords.ts';

after(close);

const empty: WeatherReport = {
  windFromDeg: null, windVariable: false, windKt: null, gustKt: null, swingFromDeg: null, swingToDeg: null,
  visibilityM: null, visibilityOrMore: false, visibilitySide: null, lowestM: null, lowestSide: null, runwayVisibility: [], weather: [], noWeather: false, recent: [],
  clouds: [], noClouds: false, temperatureC: null, dewPointC: null, qnhHpa: null, qnhInHg: null, windShear: [], windShearAll: false,
  noChange: false, trend: [], automatic: false, corrected: false, special: false, hasRemarks: false,
  approaches: [], transitionLevel: null, missing: [], notGiven: [], unread: [], moreUnread: false,
};
const at = (report: Partial<WeatherReport> | null, more: Partial<AirportWeather> = {}): AirportWeather => ({
  icao: 'XEXA', source: 'activeSky', letter: null, was: null, at: '2026-01-10T16:20:00Z', readAt: '2026-01-10T16:21:00Z',
  report: report && { ...empty, ...report }, text: 'XEXA 101620Z', why: null, differs: null, ...more,
});
const trend = (kind: WeatherTrend['kind'], report: Partial<WeatherReport>, more: Partial<WeatherTrend> = {}): WeatherTrend =>
  ({ kind, chance: null, from: null, until: null, at: null, report: { ...empty, ...report }, ...more });
const rows = (report: Partial<WeatherReport>, more: Partial<AirportWeather> = {}) => {
  const card = weatherCard(at(report, more), []);
  return [...card.rows, ...card.more];
};
const said = (key: WeatherRow['key'], report: Partial<WeatherReport>, more: Partial<AirportWeather> = {}) => rows(report, more).find((r) => r.key === key)?.text;

/** 22012G22KT 180V240 6000 4000NE R27/0600U -RA BKN018 OVC040 12/09 A2980 RERA WS R27 TEMPO 3000 SHRA RMK …, automatic. */
const full: Partial<WeatherReport> = {
  windFromDeg: 220, windKt: 12, gustKt: 22, swingFromDeg: 180, swingToDeg: 240, visibilityM: 6000, lowestM: 4000, lowestSide: 'NE',
  runwayVisibility: [{ runway: '27', metres: 600, toMetres: null, bound: null, tendency: 'rising' }], weather: ['-RA'], recent: ['RA'],
  clouds: [{ cover: 'BKN', baseFt: 1800, kind: null }, { cover: 'OVC', baseFt: 4000, kind: null }], temperatureC: 12, dewPointC: 9, qnhHpa: 1009, qnhInHg: 29.8,
  windShear: ['27'], trend: [trend('tempo', { visibilityM: 3000, weather: ['SHRA'] })], automatic: true, hasRemarks: true,
};

test('the box says every part of a report, in the words and the order of frame 40', () => {
  const box = frame('17 f40').querySelector('.ol-wx')!;
  const drawn = [...box.querySelectorAll('.ol-wx__rows li')].map((li) => [li.querySelector('use')!.getAttribute('href')!.slice(3), li.textContent]);
  assert.deepEqual(rows(full).map((r) => [r.icon, r.text]), drawn);
  assert.equal(drawn.length, 8);
  const card = weatherCard(at(full), []);
  assert.deepEqual([card.rows.length, card.more.length], [...box.querySelectorAll('.ol-wx__rows')].map((ul) => ul.children.length));
});

test('the wind and how it swings', () => {
  // 22012KT 180V240, VRB03KT 350V020, 22012KT 000V090
  assert.equal(said('wind', { windFromDeg: 220, windKt: 12, swingFromDeg: 180, swingToDeg: 240 }), 'Wind from the south-west, 220°, 12 kt, swinging between 180° and 240°');
  assert.equal(said('wind', { windVariable: true, windKt: 3, swingFromDeg: 350, swingToDeg: 20 }), 'Wind from changing directions, 3 kt, swinging between 350° and 020°');
  assert.equal(said('wind', { windFromDeg: 50, windKt: 12, swingFromDeg: 0, swingToDeg: 90 }), 'Wind from the north-east, 050°, 12 kt, swinging between 360° and 090°');
});

test('the lowest visibility, its side, and along a runway', () => {
  // 6000 1500SW; 6000 1500
  assert.equal(said('visibility', { visibilityM: 6000, lowestM: 1500, lowestSide: 'SW' }), '6 km. Lowest 1,500 m to the south-west');
  assert.equal(said('visibility', { visibilityM: 6000, lowestM: 1500 }), '6 km. Lowest 1,500 m');
  // 4000NE and no other value; 4000NE 2000S
  assert.equal(said('visibility', { visibilityM: 4000, visibilitySide: 'NE', weather: ['-RA'] }), '4,000 m to the north-east in light rain');
  assert.equal(said('visibility', { visibilityM: 4000, visibilitySide: 'NE', lowestM: 2000, lowestSide: 'S' }), '4,000 m to the north-east. Lowest 2,000 m to the south');
  // R09L/P2000N R33/M0050D R15/0400V0900
  assert.equal(said('visibility', { visibilityM: 800, weather: ['FG'], runwayVisibility: [
    { runway: '09L', metres: 2000, toMetres: null, bound: 'more', tendency: 'steady' }, { runway: '33', metres: 50, toMetres: null, bound: 'less', tendency: 'falling' },
    { runway: '15', metres: 400, toMetres: 900, bound: null, tendency: null }] }),
  '800 m in fog. Runway 09L: more than 2,000 m along the runway, steady. Runway 33: less than 50 m along the runway, falling. Runway 15: 400 to 900 m along the runway');
  // NSW
  assert.equal(said('visibility', { visibilityM: 10000, visibilityOrMore: true, noWeather: true }), 'More than 10 km. No weather that matters');
});

test('recent weather, the dew point and both pressures', () => {
  assert.equal(said('recent', { recent: ['RA', 'TS', 'XX'] }), 'Recent rain, thunderstorm and XX');
  assert.equal(said('recent', { recent: ['FC'] }), 'Recent funnel cloud');
  // 12/09, M02/M03
  assert.equal(said('temperature', { temperatureC: 12, dewPointC: 9, qnhHpa: 1009 }), '12 °C, dew point 9 °C · QNH 1009');
  assert.equal(said('temperature', { temperatureC: -2, dewPointC: -3 }), '-2 °C, dew point -3 °C');
  assert.equal(said('temperature', { qnhHpa: 1013, qnhInHg: 29.92 }), 'QNH 1013 (29.92 inHg)');
});

test('wind shear at one runway, at some, at all', () => {
  assert.equal(said('shear', { windShear: ['27'] }), 'Wind shear reported: runway 27');
  assert.equal(said('shear', { windShear: ['27L', '09'] }), 'Wind shear reported: runways 27L and 09');
  assert.equal(said('shear', { windShearAll: true }), 'Wind shear reported: all runways');
});

test('what comes next', () => {
  assert.equal(said('trend', { noChange: true }), 'Next two hours: no change that matters');
  // TEMPO TL1130 3000 SHRA BECMG FM1030 25020KT CAVOK PROB30 0800 FG
  assert.equal(said('trend', { trend: [
    trend('tempo', { visibilityM: 3000, weather: ['SHRA'] }, { until: '11:30' }),
    trend('becoming', { windFromDeg: 250, windKt: 20, visibilityM: 10000, visibilityOrMore: true, noClouds: true }, { from: '10:30' }),
    trend('chance', { visibilityM: 800, weather: ['FG'] }, { chance: 30 }),
  ] }), 'Expected: at times 3,000 m in rain showers, until 11:30Z; becoming wind from the west, 250°, 20 kt, more than 10 km, no clouds that matter, from 10:30Z; 30% chance of 800 m in fog');
  // PROB40 TEMPO AT1200 NSW XYZ
  assert.equal(said('trend', { trend: [trend('tempo', { noWeather: true, notGiven: ['//'], unread: ['XYZ'] }, { chance: 40, at: '12:00' })] }),
    'Expected: 40% chance, at times no weather that matters, not measured: //, XYZ, at 12:00Z');
});

test('only a METAR without times of its own speaks of two hours', () => {
  const next = { trend: [trend('tempo', { visibilityM: 3000, weather: ['SHRA'] })] };
  assert.equal(said('trend', next), 'Next two hours: at times 3,000 m in rain showers');
  // TEMPORARILY 3000 METRES IN SHOWERS; NOSIG
  assert.equal(said('trend', next, { source: 'atis' }), 'Expected: at times 3,000 m in rain showers');
  assert.equal(said('trend', { noChange: true }, { source: 'atis' }), 'Expected: no change that matters');
  // TEMPO 2017/2019 3000: times nobody here reads
  assert.match(said('trend', { trend: [trend('tempo', { unread: ['2017/2019', '3000'] })] })!, /^Expected: /);
});

test('storms of their own kind have their own words', () => {
  assert.deepEqual(['FC', '+FC', '-FC', 'VCFC', '+SS', '+DS', 'SS', '+TSFC', '+FCRA', '-SNRA', '+SHSNRA', '-FZDZ', 'BCFG', '+SQ'].map(codeWords), [
    'a funnel cloud', 'a tornado or waterspout', 'a funnel cloud', 'a funnel cloud nearby', 'a heavy sandstorm', 'a heavy dust storm', 'a sandstorm',
    'a thunderstorm with a tornado or waterspout', 'a tornado or waterspout and rain', 'light snow and rain', 'heavy snow and rain showers', 'light freezing drizzle', 'patches of fog', 'heavy squalls']);
});

test('what kind of report it is, and that it has remarks', () => {
  assert.equal(said('about', { automatic: true }), 'Automatic report');
  assert.equal(said('about', { corrected: true, special: true, hasRemarks: true }), 'Corrected, special report. Remarks: in the METAR');
  assert.equal(said('about', { hasRemarks: true }, { source: 'atis' }), 'Remarks: in the ATIS');
  assert.equal(said('about', {}), undefined);
});

test('what can\'t be read stands in its own words, and that there is more is said', () => {
  assert.equal(said('notGiven', { notGiven: ['VV///', '//'] }), 'Not measured: VV/// //');
  // BKN012/// 12///, 9999NDV ///09
  assert.equal(said('notGiven', { missing: ['dewPoint', 'cloudKind'] }), 'Not measured: dew point, type of cloud');
  assert.equal(said('notGiven', { missing: ['sides', 'temperature'], notGiven: ['//'] }), 'Not measured: visibility by direction, temperature, //');
  assert.equal(said('unread', { unread: ['R27/190055', 'BLN020'] }), 'R27/190055 BLN020');
  assert.equal(said('unread', { unread: ['A', 'B'], moreUnread: true }), 'A B, and more in the METAR');
});

test('the words name six layers, the picture three', () => {
  const clouds = [1, 2, 3, 4, 5, 6].map((n) => ({ cover: 'SCT', baseFt: n * 1000, kind: null }));
  const card = weatherCard(at({ clouds }), []);
  assert.equal(card.rows[0].text.split(', ').length, 6);
  assert.deepEqual(card.sky.map((l) => l.baseFt), [1000, 2000, 3000]);
});

test('the press is named after the text; the sim has none', () => {
  const s = load('vatsim-approach');
  const press = (w: Partial<AirportWeather>) => {
    s.flight!.weather!.arrival = at(full, w);
    const page = render(s);
    const button = page.app.querySelector('.ol-wx__foot button')?.textContent ?? null;
    assert.doesNotMatch(page.app.textContent!, /Original text/);
    page.unmount();
    return button;
  };
  assert.deepEqual([press({}), press({ source: 'atis', letter: 'K' }), press({ source: 'sim', text: null }), press({ source: null, report: null, text: 'XEXA INFORMATION K' })],
    ['METAR', 'ATIS', null, 'ATIS']);
});

test('the box beside the open leg leaves out no weather', () => {
  for (const name of names) {
    const s = load(name);
    const card = legWeather(openLeg(s, false), s);
    if (!card || card.none) continue;
    const whole = ticketWeather(s).find((w) => w.title === card.title)!;
    const weather = (rows: WeatherRow[]) => rows.filter((r) => r.key !== 'runway' && r.key !== 'approach');
    assert.deepEqual([weather(card.rows), card.more], [weather(whole.rows), whole.more], name);
  }
});

// X35. An ATIS is typed by anyone who controls, a METAR comes from another program's file.
test('outside text in any part of the box is drawn as text, with the press open', () => {
  const evil = ['<img src=x onerror=alert(1)>', '<script>alert(1)</script>', '"><svg onload=alert(1)>'];
  const words = evil.join(' ');
  const bad = words as never;
  for (const source of ['atis', 'activeSky'] as const) {
    const inner: Partial<WeatherReport> = {
      ...full, weather: evil, recent: evil, windShear: evil, notGiven: evil, unread: evil, moreUnread: true, lowestSide: words, visibilitySide: words, approaches: evil,
      runwayVisibility: [{ runway: words, metres: 600, toMetres: null, bound: bad, tendency: bad }],
      clouds: evil.map((cover, i) => ({ cover, baseFt: 1000 * (i + 1), kind: words })),
    };
    const s = load('vatsim-approach');
    s.flight!.weather!.arrival = at({ ...inner, trend: [trend('tempo', inner, { from: words, until: words, at: words })] }, { source, letter: source === 'atis' ? words : null, was: words, text: words });
    const page = render(s);
    const box = page.app.querySelector('.ol-wx')!;
    page.click(box.querySelector('.ol-wx__foot button')!);
    assert.equal(box.querySelector('.ol-wx__text')!.textContent, words);
    for (const row of ['visibility', 'recent', 'clouds', 'shear', 'trend', 'notGiven', 'unread'] as const) {
      const text = [...weatherCard(s.flight!.weather!.arrival!, []).rows, ...weatherCard(s.flight!.weather!.arrival!, []).more].find((r) => r.key === row)!.text;
      for (const e of evil) assert.ok(text.includes(e), `${row}: ${e}`);
      assert.ok([...box.querySelectorAll('.ol-wx__rows span')].some((e) => e.textContent === text), row);
    }
    // The picture's spoken name too.
    const sky = box.querySelector('.ol-wx__sky')!;
    for (const e of evil) assert.ok(sky.getAttribute('aria-label')!.includes(e), e);
    assert.equal(box.querySelectorAll('img, script, [onload], [onerror]').length, 0);
    // Its own drawings and no other: an icon for the title and for each row and note, and the picture.
    const own = 1 + box.querySelectorAll('.ol-wx__rows li').length + box.querySelectorAll('.ol-wx__differs').length + 1;
    assert.equal(box.querySelectorAll('svg').length, own);
    assert.equal(box.querySelectorAll('svg.wp-icon, svg.ol-wx__sky').length, own);
    page.unmount();
  }
  for (const file of ['components/WeatherCard.tsx', 'weatherWords.ts']) {
    assert.doesNotMatch(readFileSync(new URL(`./${file}`, import.meta.url), 'utf8'), /dangerouslySetInnerHTML|innerHTML|outerHTML|insertAdjacentHTML|\beval\(|new Function/, file);
  }
});
