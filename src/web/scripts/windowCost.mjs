// What wayPoint's own window costs: the built program runs with a folder and a port of its own, and its window is really on the screen. The page is told
// a reading a second of the example flight in cruise, as the core told it in the pinned answer, so both pages get the same. The page of today and the
// new one are measured in turns, shown and hidden, so what else the PC does falls on both.
// It never starts or asks the sim. It reads the program, sends nothing, writes only its table into --out, and ends the program in `finally`.
//
//   node scripts/windowCost.mjs [--rounds 3] [--seconds 20] [--only new-rain,old] [--out <folder>]
//
// Take the lock of the tests first (mkdir C:/dev/waypoint-fulltest.lock): other runs with real windows disturb it.
import { spawn } from 'node:child_process';
import { existsSync, mkdirSync, writeFileSync } from 'node:fs';
import { join } from 'node:path';
import { costView, later } from '../src/testing/costViews.ts';
import { counts, drawn, measured } from './cost.mjs';
import { browserOf, pageOf, sleep } from './edge.mjs';
import { guard, openHeld } from './held.mjs';
import { startProgram } from './views.mjs';

const args = process.argv.slice(2), given = (name, or) => { const at = args.indexOf(`--${name}`); return at < 0 ? or : args[at + 1]; };
const rounds = Number(given('rounds', 3)), seconds = Number(given('seconds', 20)), only = given('only')?.split(','), out = given('out');

/** One answer of PowerShell, which every Windows has. */
const shell = (script) => new Promise((ok, fail) => {
  const child = spawn('powershell', ['-NoProfile', '-NonInteractive', '-Command', script], { windowsHide: true, stdio: ['ignore', 'pipe', 'pipe'] });
  let text = '', wrong = '';
  child.stdout.on('data', (d) => { text += d; });
  child.stderr.on('data', (d) => { wrong += d; });
  child.once('error', fail);
  child.once('exit', (code) => (code === 0 ? ok(text) : fail(new Error(wrong || `PowerShell ended with ${code}`))));
});
/** The graphics card in percent, one reading a second: what these processes take, and all others. Of its engines the one that is used most, as the Task Manager says it. */
async function graphics(pids, s) {
  const text = await shell(`Get-Counter '\\GPU Engine(*)\\Utilization Percentage' -SampleInterval 1 -MaxSamples ${s} -ErrorAction SilentlyContinue | ForEach-Object { $_.CounterSamples } | Where-Object { $_.CookedValue -gt 0 } | ForEach-Object { $_.InstanceName + ' ' + $_.CookedValue.ToString([Globalization.CultureInfo]::InvariantCulture) }; exit 0`);
  const mine = new Map(), rest = new Map();
  for (const line of text.split(/\r?\n/)) {
    const [, pid, engine, value] = /^pid_(\d+)_(.*) ([\d.E+-]+)$/.exec(line.trim()) ?? [];
    if (pid) { const to = pids.includes(Number(pid)) ? mine : rest; to.set(engine, (to.get(engine) ?? 0) + Number(value) / s); }
  }
  const most = (of) => Math.round(Math.max(0, ...of.values()) * 10) / 10;
  return { card: most(mine), cardOthers: most(rest) };
}
/** Puts the window of this program away, or back. 6 minimises, 9 restores: the program itself then hides its page. */
const window = (pid, how) => shell(`Add-Type -Namespace W -Name U -MemberDefinition '[DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int n);'; $h = (Get-Process -Id ${pid}).MainWindowHandle; if ($h -eq 0) { exit 3 }; [void][W.U]::ShowWindow($h, ${how}); exit 0`);

/** What is measured: the scene, whether it is on the page of today, whether the page is in front, whether the window is put away. */
const cases = {
  old: { scene: 'cruise/rain', look: '', until: '.wp-app' }, 'new-rest': { scene: 'cruise/rain' }, 'new-rain': { scene: 'cruise/rain', front: true }, 'new-wind': { scene: 'cruise/wind', front: true },
  'new-climb': { scene: 'climb/none', front: true }, 'new-work': { scene: 'file/none', front: true }, 'new-work-rain': { scene: 'file/rain', front: true }, 'new-still': { scene: 'cruise/rain', front: true, look: '?look=line&motion=still' },
  'old-hidden': { scene: 'cruise/rain', look: '', until: '.wp-app', hidden: true }, 'new-hidden': { scene: 'cruise/rain', hidden: true },
};
const names = Object.keys(cases).filter((c) => !only || only.includes(c));
if (!names.length || !(rounds > 0) || !(seconds > 0)) { console.log(`nothing to measure: there are ${Object.keys(cases).join(', ')}`); process.exit(1); }

const rows = [], program = await startProgram({ seen: true, speed: 1 });
let page, browser;
try {
  const profile = join(program.data, 'replay', 'app-profile', 'EBWebView');
  for (let i = 0; i < 100 && !existsSync(join(profile, 'DevToolsActivePort')); i++) await sleep(200);
  await sleep(3000);
  page = await pageOf({ profile });
  browser = await browserOf({ profile });
  await page.send('Performance.enable');
  await page.send('Page.addScriptToEvaluateOnNewDocument', { source: counts });
  const now = { answers: {}, count: new Map(), asking: new Map() }, wrongs = new Set();
  await guard(page, program.url, now, (why) => wrongs.add(why));
  for (let round = 0; round < rounds; round++) for (const name of names) {
    const { scene, look, until = '.wl-line', front = false, hidden = false } = cases[name], told = costView(...scene.split('/'));
    await window(program.pid, 9);
    await openHeld(page, program.url, { told, look, until, answers: { 'sessions/check': told } }, now);
    // Said to the page for each case: whoever clicks elsewhere on this PC changes nothing.
    await page.evaluate(`document.hasFocus = () => ${front}; dispatchEvent(new Event('${front ? 'focus' : 'blur'}'))`);
    if (hidden) await window(program.pid, 6);
    await sleep(4000);
    let second = 0;
    const flown = (s) => async () => { for (const end = performance.now() + s * 1000; performance.now() < end;) { await page.evaluate(`window.heldTell(${JSON.stringify(JSON.stringify(later(told, ++second)))})`); await sleep(990); } };
    const is = await page.evaluate("({ hidden: document.hidden, focus: document.hasFocus(), size: innerWidth + 'x' + innerHeight, moving: document.querySelectorAll('[data-move=on]:not([data-held])').length, stage: document.querySelector('.wl-sentence, h1')?.textContent ?? '' })");
    if (is.hidden !== hidden) throw new Error(`${name}: the page is ${is.hidden ? 'hidden' : 'shown'}`);
    const { pids, ...cost } = await measured(page, browser, flown(seconds)), many = Math.min(seconds, 15), [card] = await Promise.all([graphics([program.pid, ...pids], many), flown(many)()]), frames = await drawn(page, browser, flown(5));
    rows.push({ name, round, ...is, ...cost, ...card, ...frames });
    console.log(`${name} ${round + 1}, ${is.size}, ${is.moving} moving, "${is.stage}": page ${cost.page} %, graphics process ${cost.gpu} %, whole browser ${cost.all} %, card ${card.card} %, script ${cost.scriptMs} ms/s, frames ${frames.perSecond}/s; the rest: processor ${cost.others} %, card ${card.cardOthers} %`);
  }
  for (const why of wrongs) console.log(`FAIL ${why}`);
  if (wrongs.size) process.exitCode = 1;
  const middle = (all) => { const s = all.toSorted((a, b) => a - b); return s[s.length >> 1]; };
  console.log('\nThe middle of the rounds: name, page %, graphics process %, card %, script ms/s, frames/s');
  for (const name of names) { const own = rows.filter((r) => r.name === name); console.log([name, ...['page', 'gpu', 'card', 'scriptMs', 'perSecond'].map((k) => middle(own.map((r) => r[k])))].join('  ')); }
} finally {
  browser?.close();
  page?.close();
  await program.stop();
}
if (out) {
  mkdirSync(out, { recursive: true });
  writeFileSync(join(out, 'windowCost.json'), JSON.stringify(rows, null, 1));
}
