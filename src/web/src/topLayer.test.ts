import assert from 'node:assert/strict';
import { readdirSync, readFileSync } from 'node:fs';
import { after, test } from 'node:test';
import { act, close, document, render, window, type Page } from './testing/dom.ts';
import { load, loadSetup } from './testing/snapshots.ts';
import { EDGE, GAP, place, showOnTop, triggerOf } from './topLayer.ts';

after(close);

// jsdom has no top layer: a stand-in that keeps which boxes are shown, as Edge would.
const shown = new Set<Element>();
const proto = window.HTMLElement.prototype as unknown as Record<string, unknown>;
function giveTopLayer() {
  proto.showPopover = function (this: HTMLElement) {
    if (this.getAttribute('popover') == null) throw new Error('not a popover');
    shown.add(this);
  };
  proto.hidePopover = function (this: HTMLElement) { shown.delete(this); };
}
function takeTopLayer() {
  delete proto.showPopover;
  delete proto.hidePopover;
  shown.clear();
}
const onTop = () => [...shown].filter((e) => e.isConnected);

const view = { width: 1280, height: 800 };
const box = { width: 200, height: 100 };
const rect = (left: number, top: number, width = 24, height = 24) => ({ left, top, right: left + width, bottom: top + height });

test('N1.2: under the trigger with left edges in line; align end puts the right edges in line', () => {
  assert.deepEqual(place(rect(100, 100), box, view), { left: 100, top: 124 + GAP });
  assert.deepEqual(place(rect(400, 100), box, view, 'end'), { left: 424 - 200, top: 124 + GAP });
});

test('N1.2: a trigger in each corner: the box stays inside the window, at least 8 px from its edges', () => {
  const corners = {
    'top left': rect(0, 0), 'top right': rect(view.width - 24, 0),
    'bottom left': rect(0, view.height - 24), 'bottom right': rect(view.width - 24, view.height - 24),
  };
  for (const [name, t] of Object.entries(corners)) {
    for (const align of [undefined, 'end']) {
      const at = place(t, box, view, align);
      assert.ok(at.left >= EDGE && at.left + box.width <= view.width - EDGE, `${name} ${align}: left ${at.left}`);
      assert.ok(at.top >= EDGE && at.top + box.height <= view.height - EDGE, `${name} ${align}: top ${at.top}`);
      // Top corners open below, bottom corners above: never over the trigger.
      if (name.startsWith('top')) assert.equal(at.top, t.bottom + GAP, name);
      else assert.equal(at.top, t.top - GAP - box.height, name);
    }
  }
});

test('N1.2: no room below: above; data-side top asks for above first, and goes below when there is no room above', () => {
  assert.equal(place(rect(100, 700), box, view).top, 700 - GAP - 100);
  assert.equal(place(rect(100, 400), box, view, null, 'top').top, 400 - GAP - 100);
  assert.equal(place(rect(100, 20), box, view, null, 'top').top, 44 + GAP);
  // A phone 375 px wide: a box as wide as the window less its edges keeps 8 px on both sides.
  const phone = { width: 375, height: 700 };
  const at = place(rect(340, 100), { width: 375 - 2 * EDGE, height: 80 }, phone, 'end');
  assert.equal(at.left, EDGE);
});

/** A trigger and its box in the page, with rectangles a browser would give. */
function made(triggerAt = rect(100, 100), size = box) {
  const anchor = document.createElement('span');
  anchor.className = 'wp-anchor';
  const trigger = document.createElement('button');
  trigger.setAttribute('aria-controls', 'tl-box');
  const el = document.createElement('span');
  el.className = 'wp-popover';
  el.id = 'tl-box';
  el.textContent = 'Example tip';
  anchor.append(trigger, el);
  document.body.append(anchor);
  trigger.getBoundingClientRect = () => ({ ...triggerAt, x: triggerAt.left, y: triggerAt.top, width: triggerAt.right - triggerAt.left, height: triggerAt.bottom - triggerAt.top, toJSON: () => ({}) });
  el.getBoundingClientRect = () => ({ left: 0, top: 0, right: size.width, bottom: size.height, x: 0, y: 0, ...size, toJSON: () => ({}) });
  return { anchor, trigger, el, drop: () => anchor.remove() };
}

test('N1.1: shown on open in the top layer, with popover manual and fixed at its place; hidden on close, as before', () => {
  giveTopLayer();
  try {
    const { trigger, el, drop } = made();
    assert.equal(triggerOf(el), trigger);
    let left = 0;
    const s = showOnTop(el, trigger, () => left++);
    assert.equal(el.getAttribute('popover'), 'manual');
    assert.deepEqual(onTop(), [el]);
    assert.equal(el.style.position, 'fixed');
    assert.equal(el.style.left, '100px');
    assert.equal(el.style.top, `${124 + GAP}px`);
    s.hide();
    assert.deepEqual(onTop(), []);
    assert.equal(el.hasAttribute('popover'), false);
    assert.equal(el.hasAttribute('style'), false, 'its own drawing again');
    assert.equal(left, 0);
    drop();
  } finally { takeTopLayer(); }
});

test('N1.2: a scroll that moves the trigger, or a new window width, closes it; a list beside it scrolling does not', () => {
  giveTopLayer();
  try {
    const { trigger, el, drop } = made();
    const beside = document.createElement('div');
    document.body.append(beside);
    let left = 0;
    const s = showOnTop(el, trigger, () => left++);
    beside.dispatchEvent(new window.Event('scroll'));
    el.dispatchEvent(new window.Event('scroll'));
    assert.equal(left, 0, 'not moved along, not closed');
    document.body.dispatchEvent(new window.Event('scroll'));
    assert.equal(left, 1);
    document.dispatchEvent(new window.Event('scroll'));
    assert.equal(left, 2);
    const { innerWidth } = window;
    resize(innerWidth + 100, window.innerHeight);
    assert.equal(left, 3);
    resize(innerWidth, window.innerHeight);
    s.hide();
    window.dispatchEvent(new window.Event('resize'));
    document.dispatchEvent(new window.Event('scroll'));
    assert.equal(left, 3, 'gone with the box');
    beside.remove();
    drop();
  } finally { takeTopLayer(); }
});

/** The window as a browser resizes it. */
function resize(width: number, height: number) {
  Object.defineProperty(window, 'innerWidth', { value: width, configurable: true, writable: true });
  Object.defineProperty(window, 'innerHeight', { value: height, configurable: true, writable: true });
  window.dispatchEvent(new window.Event('resize'));
}

test('N1.2: a new height alone (a phone\'s address bar, the soft keyboard) keeps it open and places it again; a new width closes it', () => {
  giveTopLayer();
  const { innerWidth, innerHeight } = window;
  try {
    // A trigger on a 375 px phone: the box opens under it while there is room.
    resize(375, 800);
    const { trigger, el, drop } = made(rect(20, 250), { width: 200, height: 100 });
    let left = 0;
    const s = showOnTop(el, trigger, () => left++);
    assert.equal(el.style.top, `${274 + GAP}px`);
    // The keyboard rises: 500 px less height. Still open, now above the trigger.
    resize(375, 300);
    assert.equal(left, 0, 'a new height alone does not close it');
    assert.deepEqual(onTop(), [el]);
    assert.equal(el.style.top, `${250 - GAP - 100}px`);
    resize(375, 800);
    assert.equal(left, 0);
    // Turned on its side: a new width closes it.
    resize(812, 375);
    assert.equal(left, 1);
    s.hide();
    drop();
  } finally {
    resize(innerWidth, innerHeight);
    takeTopLayer();
  }
});

test('N1.2: a box wider than the window less its edges is narrowed to it', () => {
  giveTopLayer();
  const { innerWidth } = window;
  try {
    const { trigger, el, drop } = made(rect(10, 10), { width: innerWidth + 50, height: 40 });
    const s = showOnTop(el, trigger, () => {});
    assert.equal(el.style.maxWidth, `${(document.documentElement.clientWidth || innerWidth) - 2 * EDGE}px`);
    assert.equal(el.style.left, `${EDGE}px`);
    s.hide();
    drop();
  } finally { takeTopLayer(); }
});

test('N1.5: a browser without showPopover keeps today\'s drawing: no attribute, no style, no error', () => {
  const { trigger, el, drop } = made();
  const s = showOnTop(el, trigger, () => assert.fail('never closed by the helper'));
  assert.equal(el.hasAttribute('popover'), false);
  assert.equal(el.hasAttribute('style'), false);
  s.place();
  s.hide();
  document.dispatchEvent(new window.Event('scroll'));
  drop();
});

test('N1.5: a browser that refuses showPopover also keeps today\'s drawing', () => {
  proto.showPopover = () => { throw new Error('refused'); };
  proto.hidePopover = () => {};
  try {
    const { trigger, el, drop } = made();
    showOnTop(el, trigger, () => {});
    assert.equal(el.hasAttribute('popover'), false);
    drop();
  } finally { takeTopLayer(); }
});

// The page with a top layer.
const tick = () => act(async () => {});
async function nav(page: Page, place: string) {
  page.click(page.all('.wp-nav-rail__item').find((a) => a.textContent === place)!);
  await tick();
}

test('page', async (t) => {
  await t.test('N1.1, N1.4: a tip opens on a click into the top layer and closes on the second; Esc closes and returns the focus', async () => {
    giveTopLayer();
    const page = render(load('start-empty'), { setup: loadSetup('connections') });
    await nav(page, 'Flows');
    const trigger = page.find<HTMLButtonElement>('[aria-controls="tip-flow-actions"]');
    const tip = page.find('#tip-flow-actions');
    page.click(trigger);
    assert.deepEqual(onTop(), [tip]);
    assert.equal(tip.getAttribute('popover'), 'manual');
    assert.equal(tip.closest('.wp-anchor')?.contains(trigger), true, 'still beside its trigger in the tree');
    page.click(trigger);
    assert.deepEqual(onTop(), []);
    assert.equal(tip.hidden, true);
    assert.equal(tip.hasAttribute('popover'), false);
    page.click(trigger);
    trigger.blur();
    page.key('Escape');
    assert.deepEqual(onTop(), []);
    assert.equal(document.activeElement, trigger);
    page.unmount();
    takeTopLayer();
  });

  await t.test('N1.4: one at a time: a second popover takes the place of the first', () => {
    giveTopLayer();
    const page = render(load('cruise'));
    const [a, b] = page.all('.wp-vital__main');
    page.click(a);
    page.click(b);
    assert.deepEqual(onTop(), [page.find(`#${b.getAttribute('aria-controls')}`)]);
    page.unmount();
    assert.deepEqual(onTop(), [], 'gone with the page');
    takeTopLayer();
  });

  await t.test('N1.4: the tip the mouse opened after 500 ms is on top; leaving takes it down', async () => {
    giveTopLayer();
    const page = render(load('start-empty'), { setup: loadSetup('connections') });
    await nav(page, 'Flows');
    const anchor = page.find('[aria-controls="tip-flow-actions"]').closest('.wp-tip')!;
    const move = (type: string) => act(() => { anchor.dispatchEvent(new window.PointerEvent(type, { pointerType: 'mouse', bubbles: true })); });
    move('pointerover');
    await act(() => new Promise((r) => setTimeout(r, 600)));
    assert.deepEqual(onTop(), [page.find('#tip-flow-actions')]);
    move('pointerout');
    assert.deepEqual(onTop(), []);
    page.unmount();
    takeTopLayer();
  });

  await t.test('X26: a popover open when a question rises is taken down: nothing stays on top', () => {
    giveTopLayer();
    const page = render(load('cruise'));
    page.click(page.find('.wp-vital__main'));
    assert.equal(onTop().length, 1);
    page.update(load('interrupted-sim-closed'));
    assert.deepEqual(onTop(), []);
    assert.equal(document.querySelectorAll('[popover]').length, 0);
    page.unmount();
    takeTopLayer();
  });

  await t.test('X26: a countdown beginning takes it down too', () => {
    giveTopLayer();
    const s = load('vatsim-connect');
    const page = render(s);
    const gate = page.all('.ol-chip')[0];
    page.click(gate);
    assert.equal(onTop().length, 1);
    const counting = load('vatsim-connect');
    Object.assign(counting.flight!.asks!.find((a) => a.id === 'connect')!, { state: 'current', said: true, countdown: { round: 1, secondsLeft: 9 } });
    page.update(counting);
    assert.deepEqual(onTop(), []);
    page.unmount();
    takeTopLayer();
  });

  await t.test('N1.6: a menu is not put on top', () => {
    giveTopLayer();
    const page = render(load('cruise'));
    page.click(page.button('More'));
    assert.ok(page.all('.wp-menu').some((m) => !m.hidden));
    assert.deepEqual(onTop(), []);
    page.unmount();
    takeTopLayer();
  });
});

test('N1.1: every small popover is opened by the shared popups, and the top layer is reached in one place only', () => {
  const dir = new URL('./components/', import.meta.url);
  const twelve = ['Tip', 'Measure', 'GateChip', 'AskQueue', 'BoardingPass', 'ProfileChart'];
  const withPopover = readdirSync(dir).filter((f) => /className="wp-popover[ "]/.test(readFileSync(new URL(f, dir), 'utf8'))).map((f) => f.replace('.tsx', ''));
  assert.deepEqual(withPopover.sort(), [...twelve].sort());
  for (const name of twelve) {
    const text = readFileSync(new URL(`${name}.tsx`, dir), 'utf8');
    assert.match(text, /usePopup\(\)/, name);
    assert.doesNotMatch(text, /showPopover|createPortal|popover=/, `${name} has no way of its own`);
  }
  // The six tips use Tip.
  const tipUsers = readdirSync(dir).filter((f) => /<Tip\b/.test(readFileSync(new URL(f, dir), 'utf8')));
  assert.deepEqual(tipUsers.sort(), ['FlowsPage.tsx', 'HistoryPanel.tsx', 'PhoneCard.tsx', 'Settings.tsx', 'VitalBox.tsx']);
  const src = new URL('./', import.meta.url);
  const callers = readdirSync(src, { recursive: true }).map(String).filter((f) => /\.tsx?$/.test(f) && !f.endsWith('.test.ts'))
    .filter((f) => /showPopover\(|showOnTop\(/.test(readFileSync(new URL(f.replaceAll('\\', '/'), src), 'utf8')));
  // The new library may not bring in the files of today, so it has one way of its own; ui/boundary.test.ts holds it to that one.
  assert.deepEqual(callers.map((f) => f.replaceAll('\\', '/')).sort(), ['topLayer.ts', 'ui/overlay/layer.ts', 'usePopups.ts']);
});

test('N1.3: one rule takes off the browser\'s own popover look', () => {
  const css = readFileSync(new URL('../../../design-system/components.css', import.meta.url), 'utf8');
  const rule = css.match(/\.wp-popover:popover-open \{([^}]*)\}/)?.[1] ?? '';
  for (const part of ['position: fixed', 'inset: auto', 'margin: 0', 'overflow: visible']) assert.ok(rule.includes(part), part);
  // It comes after the anchor's own placing, so it wins over it.
  assert.ok(css.indexOf('.wp-popover:popover-open {') > css.indexOf('.wp-anchor > :is(.wp-menu, .wp-popover, .wp-tooltip) {'));
});

test('N1.7: the static frames show a .wp-popover the same way', () => {
  const js = readFileSync(new URL('../../../design-system/screens/screens.js', import.meta.url), 'utf8');
  assert.match(js, /if \(p\.matches\("\.wp-popover"\)\) onTop\(p, trigger, open\);/);
  assert.match(js, /p\.setAttribute\("popover", "manual"\);\s*try \{ p\.showPopover\(\); \}/);
  assert.match(js, /typeof p\.showPopover !== "function"\) return;/);
  assert.match(js, /var EDGE = 8, GAP = 4/);
  assert.equal(EDGE, 8);
  assert.equal(GAP, 4);
});

test('X27: the helper moves and shows the box and never writes its content', () => {
  for (const file of ['topLayer.ts', 'usePopups.ts', 'components/Tip.tsx']) {
    const text = readFileSync(new URL(`./${file}`, import.meta.url), 'utf8');
    assert.doesNotMatch(text, /dangerouslySetInnerHTML|innerHTML|outerHTML|insertAdjacentHTML|textContent\s*=|innerText\s*=|\.append\(|\.replaceChildren\(/, file);
  }
});
