import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { test } from 'node:test';
import { click, createElement as h, draw, part } from '../../testing/ui.ts';

const Value = await part('base/Value'), LeadValue = await part('base/LeadValue');
const fuel = { wire: 'air.fuel', label: 'Fuel, plan', figure: '5,400', unit: 'kg' };
/** What is read out. */
const heard = (place: Element) => {
  const copy = place.cloneNode(true) as Element;
  for (const hidden of copy.querySelectorAll('[aria-hidden="true"]')) hidden.remove();
  return copy.textContent!.replace(/\s+/g, ' ').trim();
};
const css = (name: string) => readFileSync(new URL(`../../../../../design-system/line/components/${name}.css`, import.meta.url), 'utf8');

test('on a phone a caution or a long tag stands whole under the figure, with its sign, and never cuts "Level"', (t) => {
  const before = window.matchMedia;
  window.matchMedia = ((query: string) => ({ matches: /max-width: 700px/.test(query), addEventListener() {}, removeEventListener() {} })) as never;
  t.after(() => { window.matchMedia = before; });
  const level = { wire: 'air.level', label: 'Level', figure: 'FL250', under: { text: 'plan FL250 here' } };
  for (const [tag, low] of [[{ text: 'QNH 29.85', tone: 'caution', icon: 'gauge', said: 'wrong now' }, true], [{ text: 'STD', tone: 'caution', icon: 'gauge' }, true], [{ text: '29.50 inHg' }, true], [{ text: 'QNH 1013' }, false], [{ text: 'not read', muted: true }, false]] as const) {
    const { place } = draw(h(Value, { ...level, tag }));
    assert.equal(place.querySelectorAll('.wl-tag').length, 1);
    assert.equal(!!place.querySelector('.wl-value__low .wl-tag'), low, tag.text);
    assert.equal(!!place.querySelector('.wl-value__label .wl-tag'), !low, tag.text);
    assert.equal(place.querySelectorAll('.wl-tag svg').length, 'icon' in tag ? 1 : 0);
    // The second line gives way to a caution alone.
    assert.equal(/plan FL250/.test(place.textContent!), !('tone' in tag), tag.text);
  }
  assert.match(heard(draw(h(Value, { ...level, tag: { text: 'QNH 29.85', tone: 'caution', said: 'wrong now' } })).place), /QNH 29\.85, wrong now/);
  assert.equal(draw(h(LeadValue, { ...level, tag: { text: 'QNH 29.85', tone: 'caution' } })).place.querySelectorAll('.wl-lead-value__label .wl-tag').length, 1, 'the large one has room');
});

for (const [name, Part, block] of [['Value', Value, 'wl-value'], ['LeadValue', LeadValue, 'wl-lead-value']] as const) {
  test(`${name}: a caution beside the label can have its sign, which nobody hears`, () => {
    const { place } = draw(h(Part, { ...fuel, tag: { text: 'QNH 1013', tone: 'caution', icon: 'gauge' } }));
    assert.equal(place.querySelectorAll('.wl-tag[data-tone="caution"] svg[aria-hidden="true"]').length, 1);
    assert.equal(heard(place), 'Fuel, plan QNH 1013 5,400 kg');
  });

  test(`${name}: its id, its state, and one phrase to read out`, () => {
    const { place, find } = draw(h(Part, { ...fuel, tag: { wire: 'air.alt', text: 'STD' }, under: { wire: 'air.level.plan', text: 'plan FL250 here' } }));
    assert.equal(find(`.${block}`).dataset.v, 'air.fuel');
    assert.equal(find(`.${block}`).dataset.state, 'ok');
    assert.equal(heard(place), 'Fuel, plan STD 5,400 kg plan FL250 here');
    assert.deepEqual([...place.querySelectorAll<HTMLElement>('[data-v]')].map((v) => v.dataset.v), ['air.fuel', 'air.alt', 'air.level.plan']);
  });

  test(`${name}, risk 1: an old reading keeps its figure, is muted, does not roll and says its age with a sign`, () => {
    const { place, find, again } = draw(h(Part, fuel));
    assert.ok(place.querySelector<HTMLElement>('.wl-digits__reel')!.style.transform);
    again(h(Part, { ...fuel, old: '2 min old', under: { wire: 'air.plan', text: 'plan 5,000 here' } }));
    assert.equal(find(`.${block}`).dataset.state, 'stale');
    // Its word stands in place of the second line, so the colour is never all there is.
    assert.equal(heard(place), 'Fuel, plan 5,400 kg 2 min old');
    const age = find(`.${block}`).lastElementChild!;
    assert.equal(age.className, `${block}__under`);
    assert.equal(age.querySelector('use')!.getAttribute('href'), '#wl-i-stale');
    again(h(Part, { ...fuel, old: '2 min old', figure: null, state: 'sign', sign: 'no reading' }));
    assert.equal(heard(place), 'Fuel, plan no reading');
    again(h(Part, { ...fuel, old: '2 min old' }));
    assert.ok([...place.querySelectorAll<HTMLElement>('.wl-digits__reel')].every((r) => !r.style.transform));
    assert.match(css(block.slice(3)), new RegExp(`\\.${block}\\[data-state="stale"\\] \\.${block}__figure[^{]*\\{ color: var\\(--wl-color-muted\\); \\}`));
  });

  test(`${name}: what can't be read has its sign and never a figure, or is not there`, () => {
    const { place, again } = draw(h(Part, { ...fuel, state: 'sign', sign: 'no reading' }));
    assert.equal(heard(place), 'Fuel, plan no reading');
    assert.equal(place.querySelector(`.${block}__figure`), null);
    for (const missing of [{ figure: null }, { figure: undefined }, { figure: '' }, { state: 'sign' }]) {
      again(h(Part, { ...fuel, ...missing }));
      assert.equal(place.innerHTML, '', JSON.stringify(missing));
    }
  });

  test(`${name}, risk 3: markup is only text`, () => {
    const words = '<img src="x" onerror="alert(1)">';
    const { place } = draw(h(Part, { wire: 'x', label: words, figure: words, unit: words, tag: { text: words }, under: { text: words } }));
    assert.equal(place.querySelector('img'), null);
    assert.equal(place.textContent!.split(words).length, 6);
  });

  test(`${name}: with a list it is a button that says so; the list is not in it and the last line stays the last child`, () => {
    let told = 0;
    const more = { press: 'air.fuel.more', open: false, onPress: () => { told++; } };
    const { find, again } = draw(h(Part, { ...fuel, more }));
    const button = find<HTMLButtonElement>('button');
    assert.deepEqual([button.type, button.dataset.press, button.dataset.v, button.getAttribute('aria-haspopup'), button.getAttribute('aria-expanded')], ['button', 'air.fuel.more', 'air.fuel', 'dialog', 'false']);
    assert.equal(button.lastElementChild!.className, `${block}__figure`);
    // The arrow down tells what a press does: right after the label, or after its tag, also beside a sign.
    const arrow = () => find(`.${block}__label`).lastElementChild!;
    assert.deepEqual([arrow().className, arrow().previousElementSibling!.className, arrow().querySelector('use')!.getAttribute('href')], [`${block}__opens`, `${block}__name`, '#wl-i-chevron-down']);
    assert.equal(draw(h(Part, fuel)).place.querySelector('use'), null);
    click(button);
    assert.equal(told, 1);
    again(h(Part, { ...fuel, more: { ...more, open: true } }));
    assert.equal(find('button').getAttribute('aria-expanded'), 'true');
    again(h(Part, { ...fuel, more, under: { text: 'plan' } }));
    assert.equal(find('button').lastElementChild!.className, `${block}__under`);
    again(h(Part, { ...fuel, more, tag: { text: 'STD' } }));
    assert.deepEqual([arrow().className, arrow().previousElementSibling!.className], [`${block}__opens`, `${block}__tag`]);
    again(h(Part, { wire: 'x', figure: '142', more }));
    assert.equal(find(`.${block}__figure`).lastElementChild!.className, `${block}__opens`);
    again(h(Part, { ...fuel, more, state: 'sign', sign: 'no reading' }));
    assert.equal(arrow().className, `${block}__opens`);
    assert.equal(find('button').lastElementChild!.className, `${block}__sign`);
  });
}

test('only figures roll: a number, a time, a level, also an estimate; a code and a word do not', () => {
  const rolls = (figure: string) => draw(h(Value, { wire: 'x', figure })).place.querySelector('.wl-digits') !== null;
  for (const figure of ['104', '5,400', '10:39', 'about 10:39', 'FL250', '126.700', '-3']) assert.equal(rolls(figure), true, figure);
  for (const figure of ['XX-AAA', 'XAMPLE1', '07L', 'VATSIM', 'Sent', 'No ATC seen online']) assert.equal(rolls(figure), false, figure);
});

test('a tag that is not read is muted, never a caution', () => {
  const { find } = draw(h(Value, { ...fuel, tag: { text: 'not read', tone: 'caution', muted: true } }));
  assert.equal(find('.wl-tag').dataset.tone, 'muted');
});

test('the wind\'s arrow is turned, also to 0, and left out where the way is not known', () => {
  const wind = { wire: 'air.wind', label: 'Wind', figure: '30', unit: 'kt' };
  assert.equal(draw(h(Value, { ...wind, toDeg: 0 })).find('.wl-value__arrow').style.transform, 'rotate(0deg)');
  assert.equal(draw(h(Value, { ...wind, toDeg: 270 })).find('.wl-value__arrow').style.transform, 'rotate(270deg)');
  assert.equal(draw(h(Value, wind)).place.querySelector('.wl-value__arrow'), null);
});

test('a station has the sign of its kind before its name, and the next one is the last child', () => {
  const { place, find } = draw(h(Value, { wire: 'atc.here', call: true, label: 'Example Control', icon: 'atc-control', figure: '126.700', next: { wire: 'atc.next', figure: '124.200', icon: 'atc-approach', text: 'XEXB Approach, 14 min' } }));
  assert.equal(find('.wl-value').className, 'wl-value wl-value--call');
  assert.equal(find('.wl-value__label').firstElementChild!.tagName, 'svg');
  assert.equal(find('.wl-value').lastElementChild!.getAttribute('data-v'), 'atc.next');
  assert.equal(heard(place), 'Example Control 126.700 124.200 XEXB Approach, 14 min');
});

test('the next station can stand alone, in a place of its own', () => {
  const { place, find } = draw(h(Value, { wire: 'atc.after', next: { wire: 'atc.next', figure: '124.200', icon: 'atc-approach', text: 'XEXB Approach, 14 min' } }));
  assert.equal(heard(place), '124.200 XEXB Approach, 14 min');
  assert.equal(find('.wl-value').getAttribute('data-state'), 'ok');
  assert.equal(place.querySelector('.wl-value__sign'), null);
});
