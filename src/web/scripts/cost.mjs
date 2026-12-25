// What a page takes while something plays: the processor by the browser's own processes, the script, the frames and the writing of the sky. Used by
// lineCost.mjs in a headless Edge and windowCost.mjs in the program's own window. Nothing here asks the page for a frame.
import { cpus } from 'node:os';

/** In the page, before anything of it: counts the frames its script asks for, and hands every reading on. */
export const counts = `(() => {
  const ask = window.requestAnimationFrame.bind(window), cost = window.cost = { script: 0, sky: 0, same: 0 };
  window.requestAnimationFrame = (f) => ask((now) => { cost.script++; f(now); });
  let was = null;
  new MutationObserver((all) => { for (const { target } of all) if (target.classList?.contains('wl-sky-ground')) { const now = target.getAttribute('style'); cost.sky++; if (now === was) cost.same++; was = now; } }).observe(document, { subtree: true, attributes: true, attributeFilter: ['style'] });
})()`;

/** The processor of this PC so far: all of it, and what was idle, in seconds. */
const whole = () => cpus().reduce((n, { times: t }) => ({ all: n.all + (t.user + t.nice + t.sys + t.irq + t.idle) / 1000, idle: n.idle + t.idle / 1000 }), { all: 0, idle: 0 });
const round = (n, by = 10) => Math.round(n * by) / by;

/** What `play` costs. The frames come from the browser's own record, so nothing in the page asks for one. */
export async function measured(page, browser, play) {
  const used = async () => (await browser.send('SystemInfo.getProcessInfo')).processInfo;
  const metric = async () => Object.fromEntries((await page.send('Performance.getMetrics')).metrics.map((m) => [m.name, m.value]));
  const read = async () => ({ cpu: await used(), pc: whole(), m: await metric(), page: await page.evaluate('({ ...window.cost })'), at: performance.now() });
  const a = await read();
  await play();
  const b = await read(), s = (b.at - a.at) / 1000, share = (x) => round((x / s) * 100);
  // By its process: the browser starts and ends some of its own on the way.
  const of = (type) => b.cpu.filter((p) => !type || p.type === type).reduce((n, p) => n + p.cpuTime - (a.cpu.find((q) => q.id === p.id)?.cpuTime ?? 0), 0);
  const mine = of(), others = (b.pc.all - a.pc.all) - (b.pc.idle - a.pc.idle) - mine;
  return { page: share(of('renderer')), gpu: share(of('GPU')), all: share(mine), others: share(others), pids: [...new Set(b.cpu.map((p) => p.id))], scriptMs: round(((b.m.ScriptDuration - a.m.ScriptDuration) * 1000) / s), styles: round((b.m.RecalcStyleCount - a.m.RecalcStyleCount) / s), asked: b.page.script - a.page.script, sky: b.page.sky - a.page.sky, same: b.page.same - a.page.same };
}
/** The frames that were drawn while `play` ran, by the browser's own record: it is taken apart from the processor, because writing it costs too. */
export async function drawn(page, browser, play) {
  const at = [], done = new Promise((ok) => browser.on(({ method, params }) => {
    if (method === 'Tracing.dataCollected') for (const e of params.value) if (e.name === 'DrawFrame') at.push(e.ts / 1000);
    if (method === 'Tracing.tracingComplete') ok();
  }));
  await browser.send('Tracing.start', { transferMode: 'ReportEvents', traceConfig: { includedCategories: ['disabled-by-default-devtools.timeline.frame', 'devtools.timeline.frame'], excludedCategories: ['*'] } });
  const began = performance.now();
  await play();
  const s = (performance.now() - began) / 1000;
  await browser.send('Tracing.end');
  await done;
  at.sort((x, y) => x - y);
  // A pause between two movements is no slow frame.
  const gaps = at.slice(1).map((t, i) => t - at[i]).filter((ms) => ms < 200);
  return { frames: at.length, perSecond: round(at.length / s), averageMs: gaps.length ? round(gaps.reduce((n, g) => n + g, 0) / gaps.length) : null, worstMs: gaps.length ? round(Math.max(...gaps)) : null };
}
