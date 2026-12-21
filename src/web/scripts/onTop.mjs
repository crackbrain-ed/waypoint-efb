// The top-layer check (1.0.11, N1): every small popover the walked places show (tips, How measured, a gate, the ask
// queue, Dispatched, the profile's caps) opened in turn in headless Edge at 1280 px and on a 375 px phone. It fails when
// a box is not in the top layer, lies outside the window or nearer than 8 px to its edge, or is covered anywhere: the
// element at its middle and its four corners must be the box. After Esc the box is gone, the focus is back on its
// trigger, and a real click where the box was reaches what is under it.
//
//   npm run test:ontop                      starts the built program on the example flight, as the responsive check
//   npm run test:ontop -- --url http://127.0.0.1:9642   a program that already runs
//   npm run test:ontop -- --only flows,flight --shots <folder>
import { mkdirSync, writeFileSync } from 'node:fs';
import { join } from 'node:path';
import { sleep, startEdge } from './edge.mjs';
import { chosen, fed, startProgram } from './views.mjs';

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

// In the page: the triggers of the popovers in sight, by the id they control.
const triggers = `(() => [...document.querySelectorAll('[aria-controls]')].filter((t) => {
  const box = document.getElementById(t.getAttribute('aria-controls'));
  if (!box || !box.matches('.wp-popover') || t.closest('[inert], [hidden]')) return false;
  const r = t.getBoundingClientRect();
  return r.width > 0 && r.height > 0 && getComputedStyle(t).visibility !== 'hidden';
}).map((t) => t.getAttribute('aria-controls')).filter((id, i, all) => all.indexOf(id) === i))()`;

const check = (id) => `(() => {
  const box = document.getElementById(${JSON.stringify(id)});
  const kinds = ${KINDS};
  const kind = Object.keys(kinds).find((k) => box.matches(kinds[k])) ?? 'other';
  // The example flight goes on: a gate may leave the row under its open box. Not a fault of the top layer.
  const trigger = [...document.querySelectorAll('[aria-controls=' + JSON.stringify(box.id) + ']')].find((t) => t.getClientRects().length > 0);
  if (!trigger) return { kind, gone: true, problems: [] };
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

const given = opt('url');
const program = given ? { url: given, stop: async () => {} } : await startProgram({ exe: opt('exe') });
const { page, stop } = await startEdge();
let failed = 0;
const seen = new Map();
try {
  for (const [name, reach] of [...chosen(places), more].filter(([n]) => places.includes(n))) {
    for (const [w, h, mobile] of sizes) {
      await page.size(w, h, mobile);
      await page.go(program.url);
      await page.until(`!!document.querySelector('main h1')`, 'the page');
      await sleep(500);
      page.url = program.url;
      try { await reach(page); } catch (e) { console.log(`FAIL ${name} at ${w}: ${e.message}`); failed++; continue; }
      await sleep(300);
      const ids = await page.evaluate(triggers);
      for (const id of ids) {
        await key(page, 'Escape');
        // The trigger in sight: a second one may wait hidden elsewhere.
        const q = `([...document.querySelectorAll('[aria-controls="${id}"]')].find((t) => t.getClientRects().length > 0 && !t.closest('[inert], [hidden]')) ?? null)`;
        // Only a trigger in sight now: the page may have changed its layout since.
        if (!await page.evaluate(`!!${q} && !${q}.closest('[inert], [hidden]') && ${q}.getClientRects().length > 0`)) { console.log(`  ${name} at ${w}: #${id} out of sight now, not checked`); continue; }
        await page.evaluate(`${q}.scrollIntoView({ block: 'center', inline: 'center', behavior: 'instant' })`);
        // A scroll closes an open box: it is over before the press.
        await sleep(400);
        await page.evaluate(`${q}.click()`);
        await sleep(200);
        const { kind, gone, problems, middle } = await page.evaluate(check(id));
        if (gone) { console.log(`  ${name} at ${w}: #${id} left the page with the flight, not checked`); continue; }
        seen.set(kind, (seen.get(kind) ?? 0) + 1);
        if (shots) writeFileSync(join(shots, `${name}-${w}-${id}.png`), await page.shot());
        // X26: after Esc a click where the box was reaches what is under it.
        await page.evaluate(`${q}.focus({ preventScroll: true })`);
        await key(page, 'Escape');
        await sleep(100);
        const after = await page.evaluate(`(() => {
          const box = document.getElementById(${JSON.stringify(id)});
          const out = [];
          if (box.matches(':popover-open') || box.hasAttribute('popover')) out.push('still on top after Esc');
          if (document.activeElement !== ${q}) out.push('the focus is not back on its trigger');
          window.__wpHit = null;
          window.addEventListener('click', (e) => { window.__wpHit = { inBox: box.contains(e.target), tag: e.target.tagName }; e.preventDefault(); e.stopPropagation(); }, { capture: true, once: true });
          return out;
        })()`);
        problems.push(...after);
        if (middle) {
          for (const type of ['mousePressed', 'mouseReleased']) await page.send('Input.dispatchMouseEvent', { type, x: middle[0], y: middle[1], button: 'left', clickCount: 1 });
          await sleep(50);
          const hit = await page.evaluate('window.__wpHit');
          if (!hit) problems.push('a click where it was reached nothing');
          else if (hit.inBox) problems.push('a click where it was still reached the box');
        }
        if (problems.length) {
          failed++;
          console.log(`FAIL ${name} at ${w}, ${kind} #${id}:`);
          for (const p of problems) console.log(`  ${p}`);
        }
      }
      console.log(`${name} at ${w}: ${ids.length} popovers`);
    }
  }
} finally {
  await stop();
  await program.stop();
}
console.log(`seen: ${[...seen].map(([k, n]) => `${k} ${n}`).join(', ')}`);
console.log(failed ? `${failed} failed` : 'all on top');
process.exit(failed ? 1 : 0);
