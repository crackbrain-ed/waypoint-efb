import assert from 'node:assert/strict';
import { readdirSync, readFileSync } from 'node:fs';
import { after, test } from 'node:test';
import { airport } from './testing/airports.ts';
import { act, close, render, window, type Page } from './testing/dom.ts';
import { appNames, closingNames, loadSetup, load, names, pegasusNames, planNames, vamsysNames, vatsimNames } from './testing/snapshots.ts';

after(close);

const read = (path: string) => readFileSync(new URL(path, import.meta.url), 'utf8');
const layout = read('./layout.css');
const css = read('../../../design-system/components.css') + read('./app.css') + read('./fly.css') + read('../../../design-system/flight.css') + read('../../../design-system/insights.css');
const sprites = read('../../../design-system/icons.js') + read('../../../design-system/skylines.js');
// Named in app.css: the design draws them and has no rule for them.
const unruled = new Set(['wp-profile__block-line', 'wp-profile__lines', 'wp-profile__next-k', 'wp-start__log', 'wp-profile__dot']);

const hasRule = (name: string) => unruled.has(name) || new RegExp(`\\.${name}(?![\\w-])`).test(css + layout);

/** Every class written in a className of a component, also in a branch no render takes. */
function written(source: string): string[] {
  const names: string[] = [];
  for (const match of source.matchAll(/className=(?:"([^"]*)"|\{)/g)) {
    let text = match[1];
    if (text === undefined) {
      // To the brace that closes the expression, then the strings in it.
      let [end, depth] = [match.index + match[0].length, 1];
      for (; depth > 0; end++) depth += source[end] === '{' ? 1 : source[end] === '}' ? -1 : 0;
      // A string compared with is not a class.
      const expression = source.slice(match.index + match[0].length, end - 1).replace(/[!=]== '[^']*'/g, '');
      text = [...expression.matchAll(/'([^']*)'|`([^`$]*)`/g)].map((part) => part[1] ?? part[2]).join(' ');
    }
    names.push(...text.split(/\s+/).filter(Boolean));
  }
  return names;
}

test('every class written in a component has a rule', () => {
  const folder = new URL('./components/', import.meta.url);
  const names = readdirSync(folder).flatMap((file) => written(readFileSync(new URL(file, folder), 'utf8')));
  assert.ok(names.includes('wp-toast') && names.includes('wp-vital--lead'), 'the scan reads both forms');
  assert.deepEqual([...new Set(names.filter((name) => !hasRule(name)))], []);
});

test('app.css selects nothing but what it lists', () => {
  const rules = read('./app.css').replace(/\/\*[\s\S]*?\*\//g, '');
  // The opening of an @media block is not a selector.
  const selectors = [...rules.replace(/@media[^{]*\{/g, '').matchAll(/([^{}]+)\{/g)].flatMap((rule) => rule[1].split(',').map((one) => one.replace(/^[\s}]+/, '').trim()));
  assert.deepEqual(selectors, [".wp-nav-rail__item[aria-disabled='true']", ".wp-nav-rail__item[aria-disabled='true']:hover", '.wp-ask', 'button.wp-ask__fact', ".wp-flow-pick__extra .wp-menu:not(:has([role='combobox']))", ".wp-flow-pick__extra [role='combobox']", ".wp-flow-pick__extra [role='group']", ".wp-flow-pick__extra .wp-menu:has([role='combobox'])", ".wp-flow-pick__extra [role='group'] .wp-menu__item", ".wp-flow-pick__extra [role='group'] .wp-menu__check", '.wp-app__main > .wp-wizard__column', '.wp-wizard__column > .wp-wizard__welcome', "h1[tabindex='-1']:focus-visible", "h2[tabindex='-1']:focus-visible", '.wp-wallpaper', '.wp-wallpaper > img', '.wp-wallpaper__aircraft', '.wp-wallpaper__aircraft--under', '@keyframes wp-wallpaper-arrive', 'from', 'to', '.wp-wallpaper__tint', ".wp-wallpaper__tint[data-tint='blue']", ".wp-wallpaper__tint[data-tint='green']", ".wp-wallpaper__tint[data-tint='amber']", ".wp-wallpaper__tint[data-tint='violet']", '.wp-app:has(+ .wp-wallpaper)', '.wp-wizard:has(+ .wp-wallpaper)', ':has(+ .wp-wallpaper) .wp-start__head', ':has(+ .wp-wallpaper) .wp-connections__head', ':has(+ .wp-wallpaper) .wp-page__head', ':has(+ .wp-wallpaper) .ix-head', ':has(+ .wp-wallpaper) .ix-crumb', ':has(+ .wp-wallpaper) .ix-page > .wp-page__sub', ':has(+ .wp-wallpaper) .wp-settings__nav', ':has(+ .wp-wallpaper) .wp-settings__head', ':has(+ .wp-wallpaper) .wp-page__lead', ':has(+ .wp-wallpaper) .wp-also-group', ':has(+ .wp-wallpaper) .wp-also:not(.wp-also--col)', ':has(+ .wp-wallpaper) .wp-flow-steps:not(.wp-card *)', ':has(+ .wp-wallpaper) .fx-group__head', ':has(+ .wp-wallpaper) .fx-how__head', ':has(+ .wp-wallpaper) .fx-here', ':has(+ .wp-wallpaper) .fx-or', ':has(+ .wp-wallpaper) .wp-page > .wp-stats', ':has(+ .wp-wallpaper) .wp-wizard__head', '.wp-wizard:has(+ .wp-wallpaper) .wp-wizard__column', ':has(+ .wp-wallpaper) .fx-or .fx-chip', '.wp-wizard:has(+ .wp-wallpaper) .wp-wizard__head', ':has(+ .wp-wallpaper) .ix-head', ":has(+ .wp-wallpaper) .wp-panel[data-state='unknown']", '.wp-wall__grid', '.wp-wall__own', '.wp-wall__thumb', ".wp-wall__thumb[aria-pressed='true']", '.wp-wall__thumb:disabled', '.wp-wall__picture', '.wp-wall__picture > img', '.wp-wall__name', '.wp-wall__check', '.wp-wall__strength', '.wp-wall__range', '.wp-wall__value', '.wp-wall__tints', '.wp-wall__swatch', ".wp-wall__swatch[data-tint='blue']", ".wp-wall__swatch[data-tint='green']", ".wp-wall__swatch[data-tint='amber']", ".wp-wall__swatch[data-tint='violet']", '.wp-wall__refused', '.wp-app:has(> .wp-app__bar)', '.wp-app > .wp-action-bar', 'body:has(.wp-action-bar) .wp-toast-viewport', '.wp-app:has(> .wp-app__bar) > .wp-toast-viewport', '.wp-switches', '.wp-fly', '.wp-fly__flights', '.wp-fly__aircraft', '.wp-route-form', '.wp-fly__list', '.wp-fly__list > .wp-list-row', '.wp-rest__line', '.wp-rest__items', '.wp-rest__items dt', '.wp-rest__items dd', '.wp-rest__change', '.wp-rest__change[hidden]', '.wp-flows .wp-flow-step__text', '.wp-flows .wp-flow-step__name', '.wp-flows .wp-flow-step__note', '.wp-flows .wp-flow-step__action', '.wp-flows .wp-flow-step__action > .wp-flow-step__state', '.wp-flows .wp-flow-step__action > .wp-switch', '.wp-flows .wp-flow-step__action > .wp-button', '.wp-flows .wp-flow-step__action:has(> .wp-flow-step__move)', '.wp-flows .wp-flow-step__action > .wp-flow-step__move', '.wp-flows .wp-flow-step__action:has(> .wp-flow-step__move)', '.wp-flows .wp-flow-step__action > .wp-flow-step__move', '.wp-insights__change', '.wp-coach__tools', '.wp-logbook__head > :nth-child(3)', ".wp-logbook__row[data-state='imported'] > .wp-logbook__ac", 'textarea.wp-input', '.wp-report__text', ".wp-banner[data-tone='neutral']", ".wp-banner[data-tone='neutral'] > .wp-banner__text"]);
});

test('on the tablet the controls that change Insights and the debrief are not shown', () => {
  const rules = read('./app.css').replace(/\/\*[\s\S]*?\*\//g, '');
  assert.match(rules, /@media \(max-width: 1100px\) \{\s*\.wp-insights__change, \.wp-coach__tools \{ display: none; \}\s*\.wp-logbook__head > :nth-child\(3\) \{ display: none; \}\s*\.wp-logbook__row\[data-state='imported'\] > \.wp-logbook__ac \{ display: block; grid-row: 2; grid-column: 2; \}\s*\}/);
});

test('the logbook drops the Aircraft heading with its column', () => {
  assert.match(read('./components/Logbook.tsx'), /<span>Date<\/span><span>Route<\/span><span>Aircraft<\/span>/);
  assert.match(read('../../../design-system/components.css'), /\.wp-logbook__ac \{ display: none; \}/);
});

test('the ask bar is capped at the board width, with an existing token', () => {
  const rules = read('./app.css').replace(/\/\*[\s\S]*?\*\//g, '');
  assert.match(rules, /\.wp-ask\s*\{\s*max-width:\s*var\(--width-main-wide\);\s*\}/);
  assert.match(read('../../../design-system/tokens.css'), /--width-main-wide:/);
  // The type list scrolls as a whole; the searchable one only its matches, so the field and the last entry stay.
  assert.match(rules, /\.wp-flow-pick__extra \.wp-menu:not\(:has\(\[role='combobox'\]\)\)\s*\{\s*max-height:\s*var\(--height-chart-lg\);\s*overflow-y:\s*auto;\s*\}/);
  // Under a search field: room for its focus ring, and a cap of whole rows so the top one is never cut in half.
  assert.match(rules, /\.wp-flow-pick__extra \[role='combobox'\]\s*\{\s*margin-bottom:\s*var\(--space-2\);\s*\}/);
  assert.match(rules, /\.wp-flow-pick__extra \[role='group'\]\s*\{\s*max-height:\s*calc\(var\(--hit-min\) \* 7\);\s*overflow-y:\s*auto;\s*\}/);
  assert.match(rules, /\.wp-flow-pick__extra \[role='group'\] \.wp-menu__item\s*\{[^}]*white-space:\s*nowrap;[^}]*line-height:\s*var\(--hit-min\);\s*\}/);
  assert.match(read('../../../design-system/tokens.css'), /--height-chart-lg:/);
  assert.match(rules, /\.wp-app__main > \.wp-wizard__column\s*\{\s*min-height:\s*100%;\s*justify-content:\s*center;\s*\}/);
});

test('the welcome heading keeps its space, and only the focused titles lose their ring', () => {
  const rules = read('./app.css').replace(/\/\*[\s\S]*?\*\//g, '');
  assert.match(rules, /\.wp-wizard__column > \.wp-wizard__welcome\s*\{\s*margin-top:\s*0;\s*\}/);
  assert.match(rules, /h1\[tabindex='-1'\]:focus-visible,\s*h2\[tabindex='-1'\]:focus-visible\s*\{\s*outline:\s*none;\s*\}/);
  assert.equal(rules.match(/outline/g)!.length, 1);
});

function pages(check: (page: Page, name: string) => void) {
  for (const name of [...names, ...planNames, ...vatsimNames, ...vamsysNames, ...closingNames, ...pegasusNames, ...appNames]) {
    const page = render(load(name), { lost: name === 'sim-off' });
    check(page, name);
    page.unmount();
  }
}

test('every class the page draws has a rule', () => {
  const missing = new Set<string>();
  pages((page) => {
    for (const element of [page.app, ...page.app.querySelectorAll('*')]) {
      for (const name of element.classList) {
        if (!hasRule(name)) missing.add(name);
      }
    }
  });
  assert.deepEqual([...missing], []);
});

test('every icon and drawing the page uses is in a sprite', () => {
  const missing = new Set<string>();
  pages((page) => {
    for (const use of page.app.querySelectorAll('use')) {
      const id = use.getAttribute('href')!.slice(1);
      const name = id.replace(/^(i|sky)-/, '');
      if (!sprites.includes(id) && !new RegExp(`["' ]${name}["']?\\s*:`).test(sprites)) missing.add(id);
    }
  });
  assert.deepEqual([...missing], []);
});

test('nothing is drawn as an error', () => {
  pages((page, name) => assert.equal(page.all('[data-tone="error"], [data-status="error"]').length, 0, name));
});

test('every id is used once', () => {
  pages((page, name) => {
    const ids = [...page.app.querySelectorAll('[id]')].map((element) => element.id);
    assert.deepEqual(ids.filter((id, i) => ids.indexOf(id) !== i), [], name);
  });
});

test('Fly with a typed airport and the aircraft list open draws only known classes, icons and unique ids', () => {
  const snapshot = load('start-empty');
  snapshot.setup = { ...snapshot.setup, simbrief: 'saved', featured: 'simbriefVatsim', vatsim: 'saved' };
  snapshot.now = '2026-01-10T10:00:00Z';
  const entry = (registration: string, aircraftType: string | null) => ({ registration, aircraftType, typeFrom: aircraftType ? 'found' as const : null, source: 'livery' as const });
  snapshot.offer = {
    scan: 'read', aircraft: [entry('X-EXMP', 'XTWN'), entry('X-EXMQ', null)], types: ['A319'], rememberedTypes: {}, callsign: null,
    departureTime: '2026-01-10T10:40:00+00:00',
  };
  const page = render(snapshot);
  airport(page, '#fly-from', 'XEXA');
  airport(page, '#fly-to', 'XEXB');
  // The one aircraft chip, an aircraft whose type is not known, and the type list inside it.
  page.click('.fx-facts .fx-chip');
  page.click(page.all('.fx-ac')[1]);
  page.click('#fly-type');
  assert.ok(page.all('[role=option]').length > 0);
  const classes = new Set<string>();
  for (const element of [page.app, ...page.app.querySelectorAll('*')]) for (const name of element.classList) classes.add(name);
  assert.deepEqual([...classes].filter((name) => !hasRule(name)), []);
  for (const use of page.app.querySelectorAll('use')) {
    const id = use.getAttribute('href')!.slice(1);
    assert.ok(sprites.includes(id) || new RegExp(`["' ]${id.replace(/^i-/, '')}["']?\\s*:`).test(sprites), id);
  }
  const ids = [...page.app.querySelectorAll('[id]')].map((element) => element.id);
  assert.deepEqual(ids.filter((id, i) => ids.indexOf(id) !== i), []);
  page.unmount();
});
