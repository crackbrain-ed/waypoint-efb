// The top-layer check (1.0.11, N1): every small popover the walked places show (tips, How measured, a gate, the ask
// queue, Dispatched, the profile's caps) opened in turn in headless Edge at 1280 px and on a 375 px phone. It fails when
// a box is not in the top layer, lies outside the window or nearer than 8 px to its edge, or is covered anywhere: the
// element at its middle and its four corners must be the box. After Esc the box is gone, the focus is back on its
// trigger, and a real click where the box was reaches what is under it.
//
// The example flight goes on while the check runs, so it never waits a fixed time: it waits, each time with an upper
// bound that fails naming what it waited for, until the page has done what was asked (the scroll has stopped, the box
// is open in the top layer and stands still over two frames with the fonts loaded, the box has left after Esc). A
// trigger is found and pressed in one step: one that left with the flight between two steps is reported, not pressed.
// A scroll before the press is over only once its scroll event has reached the page. A trigger inside a menu (the ask
// queue's, under More) is reached as a person does: the menu is opened again, then its item pressed.
//
// It walks the old pages (?look=old) and goes with them.
//
//   npm run test:ontop                      starts the built program on the example flight, as the responsive check
//   npm run test:ontop -- --url http://127.0.0.1:9642   a program that already runs
//   npm run test:ontop -- --only flows,flight --shots <folder>
import { mkdirSync, writeFileSync } from 'node:fs';
import { join } from 'node:path';
import { startEdge } from './edge.mjs';
import { chosen, fed, startProgram } from './views.mjs';
import { addressOf } from './whichLook.mjs';

const args = process.argv.slice(2);
const opt = (name) => { const i = args.indexOf(`--${name}`); return i >= 0 ? args[i + 1] : undefined; };
const places = opt('only')?.split(',') ?? ['ask-queue', 'flight', 'flight-online', 'flight-pass', 'flight-brief-more', 'layout-ask', 'ask-vpilot-again', 'flows', 'logbook-insights', 'settings-pin', 'debrief'];
// The ask queue opens from the card while another ask waits behind it: off VATSIM beside vPilot's connect.
const more = ['ask-queue', fed('vatsim-taxi-out-connect.json', '.ol-ask__more', (s) => ({ ...s, flight: { ...s.flight, away: {
  step: 'away', since: s.now, offline: true, callsign: 'WPT101', type: 'XTWN', here: null, online: null, observer: null, squawk: null,
  mine: null, theirs: null, line: null, button: null, fileByHand: false, notSaved: false, byHand: false, unasked: true } } }))];
const sizes = [[1280, 800, false], [375, 812, true]];
const shots = opt('shots');
if (shots) mkdirSync(shots, { recursive: true });

// The kinds of popover, by the box's class or id, so the run says which of them it saw.
const KINDS = `({ tip: '.wp-tip__body', measure: '.wp-measure', gate: '.ol-gate__told', askQueue: '.wp-ask-queue', dispatched: '.ol-pass__steps', caps: '#cap-dep, #cap-arr' })`;

// In the page: a trigger in sight. One test, used both to find the triggers and to press one.
const IN_SIGHT = `((t) => { if (t.getClientRects().length === 0 || t.closest('[inert], [hidden]')) return false;
  const r = t.getBoundingClientRect(); return r.width > 0 && r.height > 0 && getComputedStyle(t).visibility !== 'hidden'; })`;
// In the page: the popovers whose trigger is in sight, by the id they control, with their kind.
const triggers = `(() => { const kinds = ${KINDS}; const found = new Map();
  for (const t of document.querySelectorAll('[aria-controls]')) {
    const id = t.getAttribute('aria-controls'), box = document.getElementById(id);
    if (found.has(id) || !box || !box.matches('.wp-popover') || !${IN_SIGHT}(t)) continue;
    found.set(id, Object.keys(kinds).find((k) => box.matches(kinds[k])) ?? 'other');
  }
  return [...found].map(([id, kind]) => ({ id, kind })); })()`;

// In the page: the flight moved on. The pressed trigger and the box it had have both left the page.
const MOVED = `(!window.__wpPressed.isConnected && !window.__wpBox?.isConnected)`;
// In the page: the button of the closed menu that holds the trigger, or null.
const menuButton = (id) => `([...document.querySelectorAll('[aria-controls="${id}"]')].map((t) => t.closest('[hidden]')?.id).filter(Boolean)
  .map((menu) => [...document.querySelectorAll('[aria-controls]')].find((b) => b.getAttribute('aria-controls') === menu && ${IN_SIGHT}(b))).find(Boolean) ?? null)`;

const check = (id) => `(() => {
  const box = document.getElementById(${JSON.stringify(id)});
  const kinds = ${KINDS};
  // The box goes with its row when the flight moves on: nothing left to check. A box gone from under its trigger fails.
  if (${MOVED}) return { kind: 'other', gone: true, problems: [] };
  if (!box) return { kind: 'other', problems: ['the box left the page, its trigger did not'] };
  const kind = Object.keys(kinds).find((k) => box.matches(kinds[k])) ?? 'other';
  if (!box.matches(':popover-open')) return { kind, problems: ['not in the top layer' + (box.hidden ? ', and closed' : '')] };
  const r = box.getBoundingClientRect();
  const vw = document.documentElement.clientWidth, vh = document.documentElement.clientHeight;
  const problems = [];
  if (r.width === 0) {
    let e = box;
    while (e && getComputedStyle(e).display !== 'none') e = e.parentElement;
    problems.push('not drawn: ' + (e ? e.tagName + '.' + e.className + ' has display none' : 'no size'));
  }
  if (r.left < 7.5 || r.top < 7.5 || r.right > vw - 7.5 || r.bottom > vh - 7.5)
    problems.push('outside the window or nearer than 8 px: ' + [r.left, r.top, r.right, r.bottom].map(Math.round).join(',') + ' of ' + vw + 'x' + vh);
  const name = (e) => e ? e.tagName.toLowerCase() + (e.className && typeof e.className === 'string' ? '.' + e.className.trim().split(/\\s+/).join('.') : '') : 'nothing';
  // A corner is checked just inside its rounding.
  const i = Math.max(2, parseFloat(getComputedStyle(box).borderTopLeftRadius) || 0);
  for (const [x, y, where] of [[(r.left + r.right) / 2, (r.top + r.bottom) / 2, 'middle'], [r.left + i, r.top + i, 'top left'], [r.right - i, r.top + i, 'top right'],
    [r.left + i, r.bottom - i, 'bottom left'], [r.right - i, r.bottom - i, 'bottom right']]) {
    const at = document.elementFromPoint(x, y);
    if (!at || !box.contains(at)) problems.push('covered at its ' + where + ' by ' + name(at));
  }
  return { kind, problems, middle: [Math.round((r.left + r.right) / 2), Math.round((r.top + r.bottom) / 2)] };
})()`;

const key = async (page, k) => {
  for (const type of ['keyDown', 'keyUp']) await page.send('Input.dispatchKeyEvent', { type, key: k, code: k, windowsVirtualKeyCode: k === 'Escape' ? 27 : 0 });
};

// A wait on the page itself. `state` is an expression giving what is watched (a position, a flag), or null while the
// page has not got there; it counts once the same value is read again two animation frames later. Bounded: after `ms`
// it gives { late } with the label, never waits on.
const STEADY = 5000;
const steady = async (page, state, label, ms = STEADY) => {
  const started = Date.now();
  const once = `(async () => {
    const read = () => { try { const v = (${state}); return v == null ? null : JSON.stringify(v); } catch { return null; } };
    const a = read();
    // Two frames, or 500 ms where a headless window draws none: the time bound below still holds.
    await Promise.race([new Promise((ok) => requestAnimationFrame(() => requestAnimationFrame(ok))), new Promise((ok) => setTimeout(ok, 500))]);
    const b = read();
    return a !== null && a === b ? b : null;
  })()`;
  while (Date.now() - started < ms) {
    const v = await page.evaluate(once);
    if (v !== null) return { value: JSON.parse(v) };
  }
  return { late: `waited ${ms} ms for ${label}` };
};
const mustSettle = async (page, state, label, ms) => {
  const { late } = await steady(page, state, label, ms);
  if (late) throw new Error(`timed out: ${late}`);
};

// The page in sight: its heading drawn, its fonts loaded and its main area no longer changing size.
const pageReady = `document.fonts.status === 'loaded' && document.querySelector('main h1') ? document.querySelector('main').getBoundingClientRect().height : null`;

const given = opt('url');
const program = given ? { url: given, stop: async () => {} } : await startProgram({ exe: opt('exe') });
const { page, stop } = await startEdge();
let failed = 0;
const seen = new Map();
// Every kind with a trigger in sight somewhere, and where.
const inSight = new Map();
try {
  for (const [name, reach] of [...chosen(places), more].filter(([n]) => places.includes(n))) {
    for (const [w, h, mobile] of sizes) {
      await page.size(w, h, mobile);
      await page.go(addressOf(program.url, 'today'));
      page.url = addressOf(program.url, 'today');
      try {
        await mustSettle(page, pageReady, 'the page: its heading, its fonts and a main area of steady size', 15000);
        await reach(page);
        await mustSettle(page, pageReady, `${name}: its fonts and a main area of steady size`, 15000);
      } catch (e) { console.log(`FAIL ${name} at ${w}: ${e.message}`); failed++; continue; }
      // Every place walked has popovers: none in sight is the page not drawn yet, never a pass.
      try { await page.until(`${triggers}.length > 0`, `${name}: a popover's trigger in sight`, 15000); }
      catch (e) { console.log(`FAIL ${name} at ${w}: ${e.message}`); failed++; continue; }
      const found = await page.evaluate(triggers);
      const ids = found.map((f) => f.id);
      for (const { kind } of found) inSight.set(kind, [...(inSight.get(kind) ?? []), `${name} at ${w}`]);
      let before = null, checked = 0;
      for (const id of ids) {
        const problems = [];
        // The trigger in sight: a second one may wait hidden elsewhere.
        const q = `([...document.querySelectorAll('[aria-controls="${id}"]')].find(${IN_SIGHT}) ?? null)`;
        const last = before;
        try {
          // Whatever the last one left open is closed first, and gone from the top layer before this one opens. One still
          // open is the fault of the one that left it, and is named so.
          await key(page, 'Escape');
          const closed = await steady(page, `document.querySelector('.wp-popover:popover-open') ? null : true`, 'every popover to close before the next');
          if (closed.late) {
            const stuck = await page.evaluate(`[...document.querySelectorAll('.wp-popover:popover-open')].map((b) => '#' + b.id).join(', ')`);
            failed++;
            console.log(`FAIL ${name} at ${w}, #${last ?? id}:`);
            console.log(`  ${stuck || 'a box'} still open after Esc${last ? `, left by #${last} before #${id}` : ' before the first press'}: ${closed.late}`);
          }
          // That Esc also closes a menu the trigger is in, so the menu is opened again. Its button takes the focus after Esc.
          const inMenu = await page.evaluate(`(() => { window.__wpBack = null; if (${q}) return false; const b = ${menuButton(id)}; if (!b) return false; window.__wpBack = b; b.click(); return true; })()`);
          if (inMenu) await mustSettle(page, `${q} ? true : null`, `the menu that holds #${id}'s trigger to open again`);
          // Only a trigger in sight now: the page may have changed its layout since.
          if (!await page.evaluate(`!!${q}`)) { console.log(`  ${name} at ${w}: #${id} has no trigger in sight now, not checked`); continue; }
          // A scroll that moves the trigger closes an open box, and the browser tells the page of a scroll only with the
          // next frame it draws. A press before that frame opens the box, and the late scroll event closes it again. So a
          // scroll that moved the trigger counts as over once its event has reached the page, never on time alone.
          const scrolled = await page.evaluate(`(() => {
            if (window.__wpScrolls == null) { window.__wpScrolls = 0; document.addEventListener('scroll', () => window.__wpScrolls++, { capture: true, passive: true }); }
            const t = ${q};
            if (!t) return null;
            const a = t.getBoundingClientRect(), seen = window.__wpScrolls;
            t.scrollIntoView({ block: 'center', inline: 'center', behavior: 'instant' });
            const b = t.getBoundingClientRect();
            return a.left !== b.left || a.top !== b.top ? seen : -1;
          })()`);
          if (scrolled === null) { console.log(`  ${name} at ${w}: #${id} has no trigger in sight now, not checked`); continue; }
          const still = await steady(page, `(() => { const t = ${q}; if (!t) return 'gone'; if (window.__wpScrolls <= ${scrolled}) return null; const r = t.getBoundingClientRect(); return [r.left, r.top, scrollX, scrollY].map(Math.round); })()`,
            `#${id}'s trigger to stand still after the scroll, its scroll event delivered`);
          if (still.late) problems.push(still.late);
          // Found and pressed in one step: a trigger that left with the flight is not pressed.
          if (!await page.evaluate(`(() => { const t = ${q}; window.__wpPressed = t; window.__wpBox = document.getElementById(${JSON.stringify(id)}); if (!t) return false; if (window.__wpBack) t.focus({ preventScroll: true }); t.click(); return true; })()`)) {
            console.log(`  ${name} at ${w}: #${id} has no trigger in sight now, not checked`);
            continue;
          }
          before = id;
          // Open in the top layer, the fonts loaded, and the box standing still over two frames. Or the flight moved on:
          // the pressed trigger and its box both gone from the page (a gate's row drawn anew as the next one). A trigger
          // still in the page, hidden or behind a question or not, whose box does not open fails.
          const open = await steady(page, `(() => {
            if (${MOVED}) return 'moved';
            const box = document.getElementById(${JSON.stringify(id)});
            if (!box || !box.matches(':popover-open') || document.fonts.status !== 'loaded') return null;
            const r = box.getBoundingClientRect();
            return [r.left, r.top, r.width, r.height].map(Math.round);
          })()`, `#${id} to open in the top layer and stand still over two frames`);
          if (open.value === 'moved') { console.log(`  ${name} at ${w}: #${id} moved on with the flight, not checked`); continue; }
          if (open.late) problems.push(open.late);
          const { kind, gone, problems: found, middle } = await page.evaluate(check(id));
          if (gone) { console.log(`  ${name} at ${w}: #${id} left the page with the flight, not checked`); continue; }
          problems.push(...found);
          seen.set(kind, (seen.get(kind) ?? 0) + 1);
          checked++;
          if (shots) writeFileSync(join(shots, `${name}-${w}-${id}.png`), await page.shot());
          // X26: after Esc the box is gone, the focus on its trigger, and a click where the box was reaches what is under it.
          await page.evaluate(`${q}?.focus({ preventScroll: true })`);
          await key(page, 'Escape');
          const left = await steady(page, `(() => { const box = document.getElementById(${JSON.stringify(id)}); return box && (box.matches(':popover-open') || box.hasAttribute('popover')) ? null : true; })()`,
            `#${id} to leave the top layer after Esc`);
          if (left.late) problems.push('still on top after Esc: ' + left.late);
          const after = await page.evaluate(`(() => {
            const box = document.getElementById(${JSON.stringify(id)});
            const out = [];
            // A trigger the flight took away or drew anew since the press cannot take the focus back: said, not failed.
            if (${MOVED}) out.moved = true;
            else if (document.activeElement !== (window.__wpBack ?? window.__wpPressed)) out.push('the focus is not back on ' + (window.__wpBack ? "its menu's button" : 'its trigger'));
            window.__wpHit = null;
            window.addEventListener('click', (e) => { window.__wpHit = { inBox: !!box && box.contains(e.target), tag: e.target.tagName }; e.preventDefault(); e.stopPropagation(); }, { capture: true, once: true });
            return { out, moved: !!out.moved };
          })()`);
          if (after.moved) console.log(`  ${name} at ${w}: #${id} moved on with the flight before Esc, its focus not checked`);
          problems.push(...after.out);
          if (middle) {
            for (const type of ['mousePressed', 'mouseReleased']) await page.send('Input.dispatchMouseEvent', { type, x: middle[0], y: middle[1], button: 'left', clickCount: 1 });
            const hit = await steady(page, 'window.__wpHit', `the click where #${id} was to reach the page`, 2000);
            if (hit.late) problems.push('a click where it was reached nothing: ' + hit.late);
            else if (hit.value.inBox) problems.push('a click where it was still reached the box');
          }
        } catch (e) { problems.push(`the check stopped: ${e.message}`); }
        if (problems.length) {
          failed++;
          console.log(`FAIL ${name} at ${w}, #${id}:`);
          for (const p of problems) console.log(`  ${p}`);
        }
      }
      console.log(`${name} at ${w}: ${ids.length} popovers, ${checked} checked`);
    }
  }
} finally {
  await stop();
  await program.stop();
}
console.log(`seen: ${[...seen].map(([k, n]) => `${k} ${n}`).join(', ')}`);
for (const [kind, where] of inSight) {
  if (seen.get(kind)) continue;
  failed++;
  console.log(`FAIL ${kind}: checked 0, though a trigger was in sight at ${[...new Set(where)].join(', ')}`);
}
console.log(failed ? `${failed} failed` : 'all on top');
process.exit(failed ? 1 : 0);
