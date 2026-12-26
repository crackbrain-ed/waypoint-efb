// The first start of the built program from an empty profile, gone through in its own window from the splash to the first screen: on the PC with every
// answer given, on a PC where no app is found, and as a phone draws it. It fails when a question does not come, has no way on, or runs out of the
// window; when what was typed is not what the program keeps; when an old page is drawn, or when the page throws.
//
//   npm run test:first                        the program must be built, and tests/WayPoint.WindowRounds too
//   npm run test:first -- --shots <folder>    and a picture of every question
import { mkdirSync, writeFileSync } from 'node:fs';
import { join } from 'node:path';
import { sleep } from './edge.mjs';
import { found, openOwn } from './ownWindow.mjs';

const at = process.argv.indexOf('--shots'), shots = at < 0 ? null : process.argv[at + 1];
if (shots) mkdirSync(shots, { recursive: true });

/**
 * The stand-ins find every app, and only the PC's own address is served. So what this PC has and who looks is changed in the program's answers on their
 * way to the page, as the program itself says it to such a PC and to a phone; everything the page sends goes to the program as it is.
 */
const answers = (change) => `(() => {
  const real = window.fetch.bind(window), change = ${change};
  window.fetch = async (...asked) => {
    const answer = await real(...asked);
    if (!/json/.test(answer.headers.get('Content-Type') ?? '')) return answer;
    const told = await answer.clone().json().catch(() => null);
    return told && typeof told === 'object' && change(told) ? new Response(JSON.stringify(told), { status: answer.status, headers: { 'Content-Type': 'application/json' } }) : answer;
  };
})()`;
const NO_APP = `(told) => {
  if (!told.detected) return false;
  const gone = new Set(told.detected.map((d) => d.id));
  for (const one of [...told.detected, ...told.tools]) Object.assign(one, { found: false, via: null, ticked: false });
  for (const all of Object.values(told.flows ?? {})) for (const line of all) if (gone.has(line.id)) Object.assign(line, { state: 'missing', control: null });
  if (told.apps) told.apps.groups = [];
  return true;
}`;
const A_PHONE = `(told) => {
  if (told.here === 'pc') { told.here = 'device'; return true; }
  if (!told.detected) return false;
  delete told.callMe;
  if (told.apps) told.apps.canChange = false;
  return true;
}`;
/** What is typed at a question, by a word of its title, and the name the program keeps it under. */
const TYPED = [[/call you/, 'Example', 'callMe'], [/airline/, 'https://va.example.com', 'airlineSite'], [/SimBrief/, 'examplepilot', 'identifier'], [/VATSIM/, '9000001', 'vatsimId']];
const STARTS = [
  { name: 'pc', first: /^\d+ apps found$/, typed: true, asks: ['apps', 'name', 'ways', 'airline', 'planner', 'network', 'history', 'pin'] },
  { name: 'no-app', first: /^No app found$/, answers: NO_APP, offers: ['Add an app', 'Look again'], asks: ['apps', 'name', 'ways', 'airline', 'planner', 'network', 'pin'] },
  { name: 'phone', first: /^\d+ apps found$/, answers: A_PHONE, phone: true, asks: ['apps', 'ways', 'airline', 'planner', 'network', 'pin'] },
];
const TITLE = "document.querySelector('.wl-page-first__title')?.textContent ?? null";

const wrong = [];
for (const how of STARTS) {
  const say = (what) => wrong.push(`${how.name}: ${what}`);
  const { page, program, came, faults, stop } = await openOwn({ settings: null, logbook: null, speed: 1, more: ['--book-page', 'airlines'], before: how.answers && answers(how.answers) });
  try {
    if (came.join() !== 'splash,window') say(`the program did not come through its splash: ${came.join() || 'nothing seen'}`);
    if (how.phone) { await page.size(390, 844, true); await page.go(program.url); }
    await page.until(TITLE, 'the first question');
    await page.until(`${how.first}.test(${TITLE})`, `${how.first}`).catch(async () => say(`it begins with "${await page.evaluate(TITLE)}"`));
    const asked = [];
    for (let i = 0; i < 12; i++) {
      const title = await page.evaluate(TITLE);
      if (title === null) break;
      asked.push(title);
      await sleep(500);
      if (shots) writeFileSync(join(shots, `${how.name}-${i + 1}.png`), await page.shot());
      const out = await page.evaluate(`(() => { const most = document.documentElement.clientWidth; return [...document.querySelectorAll('.wl-page-first button, .wl-page-first input, .wl-page-first h2, .wl-page-first p')].filter((e) => { const b = e.getBoundingClientRect(); return e.checkVisibility() && b.width && (b.right > most + 1 || b.left < -1); }).map((e) => e.textContent || e.getAttribute('aria-label') || e.tagName); })()`);
      if (out.length) say(`"${title}": out of the window: ${out.join(', ')}`);
      if (await page.evaluate("!!document.querySelector('.wp-app, .wp-wizard')")) say(`"${title}": an old page`);
      if (!i) for (const text of how.offers ?? []) if (!await page.evaluate(`!!(${found('button', text)})`)) say(`"${title}" does not offer "${text}"`);
      if (/How do you fly/.test(title)) {
        // The first way is one with an airline, on the network: with it every question comes.
        await page.evaluate(`(() => { const one = document.querySelector('[data-press="first.way"]'); if (one.getAttribute('aria-checked') !== 'true') one.click(); })()`);
        await sleep(300);
      }
      const typed = how.typed && TYPED.find(([word]) => word.test(title));
      if (typed) await page.evaluate(`(() => { const e = document.querySelector('.wl-page-first input:not([type="password"])'); Object.getOwnPropertyDescriptor(HTMLInputElement.prototype, 'value').set.call(e, ${JSON.stringify(typed[1])}); e.dispatchEvent(new Event('input', { bubbles: true })); })()`);
      const on = await page.evaluate(`(() => { const go = (typed) => typed && ${found('.wl-page-first__go button', 'Skip')} || document.querySelector('.wl-page-first__next button'), e = go(${!typed && !/How do you fly|app/.test(title)}); if (!e || e.disabled) return false; e.click(); return true; })()`);
      if (!on) { say(`"${title}" has no way on`); break; }
      // What is saved can show a proof under its field first; the next press goes on.
      const next = `(${TITLE}) !== ${JSON.stringify(title)}`, proof = "/^Latest plan there/m.test(document.querySelector('.wl-page-first')?.innerText)";
      await page.until(`${next} || ${proof}`, 'the next question', 20000).catch(() => {});
      if (!await page.evaluate(next) && await page.evaluate(proof)) { await page.evaluate("document.querySelector('.wl-page-first__next button').click()"); await page.until(next, 'the next question').catch(() => {}); }
      if (!await page.evaluate(next)) { say(`"${title}" stays: ${(await page.evaluate("document.querySelector('.wl-page-first')?.innerText")).replace(/\s+/g, ' ').slice(0, 300)}`); break; }
    }
    if (asked.length !== how.asks.length) say(`${asked.length} questions in place of ${how.asks.length} (${how.asks.join(', ')}): ${asked.join(' / ')}`);
    await page.until(`!!document.querySelector('[data-press="fly.pick.way"]')`, 'the first screen', 15000).catch(() => say('no first screen at its end'));
    await sleep(800);
    if (shots) writeFileSync(join(shots, `${how.name}-end.png`), await page.shot());
    // The name is told to the program's own window alone, so its page asks.
    const kept = await page.evaluate(`fetch('/api/setup').then((r) => r.json())`);
    if (how.typed) for (const [, value, name] of TYPED) if (kept[name] !== value) say(`${name} is kept as ${JSON.stringify(kept[name])}, typed was ${value}`);
    if (!kept.scenarios?.length) say('no way to fly is kept');
    for (const fault of faults) say(`the page threw: ${fault}`);
    console.log(`${how.name}: ${asked.join(' / ')}`);
  } finally { await stop(); }
}
for (const w of wrong) console.log(`  ${w}`);
console.log(`${STARTS.length} first starts: ${wrong.length ? `${wrong.length} wrong` : 'all right'}`);
if (wrong.length) process.exitCode = 1;
