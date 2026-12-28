// A headless Edge driven over the DevTools protocol, with nothing but Node: used by the responsive check and the screenshots.
import { spawn } from 'node:child_process';
import { appendFileSync, existsSync, mkdirSync, mkdtempSync, readFileSync, writeFileSync } from 'node:fs';
import { rm } from 'node:fs/promises';
import { tmpdir } from 'node:os';
import { join } from 'node:path';

const edgePaths = [
  process.env.WAYPOINT_EDGE,
  'C:\\Program Files (x86)\\Microsoft\\Edge\\Application\\msedge.exe',
  'C:\\Program Files\\Microsoft\\Edge\\Application\\msedge.exe',
].filter(Boolean);

const sleep = (ms) => new Promise((r) => setTimeout(r, ms));

const over = (child) => child.exitCode !== null || child.signalCode !== null;

/** Stops a program and waits until it has exited, so its files are free; at most ten seconds. */
async function ended(child) {
  if (over(child)) return;
  const exited = new Promise((ok) => child.once('exit', ok));
  child.kill();
  await Promise.race([exited, sleep(10000)]);
}

/** Deletes a folder a program used; a file still held is tried again for a few seconds, then left with a word. */
async function gone(folder) {
  try { await rm(folder, { recursive: true, force: true, maxRetries: 10, retryDelay: 300 }); } catch (e) { console.log(`left ${folder}: ${e.message}`); }
}

/**
 * Starts Edge headless with a fresh profile and returns a page to drive. `cookies` off: it keeps none, and no page's storage.
 * `started` is told its process and its profile at once.
 */
export async function startEdge({ cookies = true, args = [], started } = {}) {
  const exe = edgePaths.find((p) => existsSync(p));
  if (!exe) throw new Error('Microsoft Edge was not found; set WAYPOINT_EDGE to msedge.exe');
  const profile = mkdtempSync(join(tmpdir(), 'wp-edge-'));
  if (!cookies) {
    mkdirSync(join(profile, 'Default'));
    writeFileSync(join(profile, 'Default', 'Preferences'), JSON.stringify({ profile: { default_content_setting_values: { cookies: 2 } } }));
  }
  // Without the updates of its own parts, which make a profile of 100 MB one of 500.
  const child = spawn(exe, ['--headless=new', '--remote-debugging-port=0', `--user-data-dir=${profile}`, '--no-first-run',
    '--no-default-browser-check', '--disable-extensions', '--disable-component-update', '--disable-background-networking', '--hide-scrollbars', '--force-device-scale-factor=1', ...args, 'about:blank'],
  { stdio: 'ignore' });
  started?.({ profile, pid: child.pid });
  const portFile = join(profile, 'DevToolsActivePort');
  let port, page;
  const stop = async () => {
    page?.close();
    await ended(child);
    await gone(profile);
  };
  try {
    for (let i = 0; i < 100 && !port; i++) {
      await sleep(100);
      if (existsSync(portFile)) port = readFileSync(portFile, 'utf8').split('\n')[0].trim();
    }
    if (!port) throw new Error('Edge did not open its debugging port');
    page = await pageOf({ profile });
  } catch (e) { await stop(); throw e; }
  return { page, stop, profile, pid: child.pid };
}

/**
 * Ends these programs and removes their folders also when the script itself is stopped from outside: a small process of its own waits for that.
 * What it gives adds one that starts later.
 */
export function tidy(...first) {
  const list = join(mkdtempSync(join(tmpdir(), 'wp-tidy-')), 'started');
  writeFileSync(list, '');
  const waits = `const { spawnSync } = require('node:child_process'), { existsSync, readFileSync, rmSync } = require('node:fs'), { basename, dirname } = require('node:path'), [run, list] = process.argv.slice(1);
    const lives = setInterval(() => {
      try { process.kill(Number(run), 0); return; } catch { clearInterval(lives); }
      // A folder that is gone: that program has ended as it should.
      const left = readFileSync(list, 'utf8').split('\\n').filter(Boolean).map((line) => JSON.parse(line)).filter((one) => existsSync(one.profile));
      // Windows gives the number of one that has ended to another program: only one that was started with its folder is ended.
      const asks = "Get-CimInstance Win32_Process -Filter '" + left.map((one) => 'ProcessId=' + one.pid).join(' or ') + "' | ForEach-Object { [string]$_.ProcessId + ' ' + $_.CommandLine }";
      const runs = left.length ? (spawnSync('powershell.exe', ['-NoProfile', '-NonInteractive', '-Command', asks], { encoding: 'utf8', windowsHide: true }).stdout || '').split('\\n') : [];
      for (const { pid, profile } of left) if (runs.some((line) => line.startsWith(pid + ' ') && line.includes(basename(profile)))) try { process.kill(pid); } catch {}
      for (const folder of [dirname(list), ...left.map((one) => one.profile)]) {
        let more = 20;
        const again = () => { try { rmSync(folder, { recursive: true, force: true }); } catch { if (more--) setTimeout(again, 500); } };
        setTimeout(again, 500);
      }
    }, 500);`;
  // Started by one that ends at once: whoever stops this script with all it has started does not find it.
  const starts = "require('node:child_process').spawn(process.execPath, ['-e', ...process.argv.slice(1)], { detached: true, windowsHide: true, stdio: 'ignore' }).unref();";
  spawn(process.execPath, ['-e', starts, waits, String(process.pid), list], { detached: true, windowsHide: true, stdio: 'ignore' }).unref();
  const add = ({ profile, pid }) => appendFileSync(list, `${JSON.stringify({ profile, pid })}\n`);
  first.forEach(add);
  return add;
}

/** The page a browser with this profile shows, to drive it as one of `startEdge`. */
export async function pageOf({ profile }) {
  const port = readFileSync(join(profile, 'DevToolsActivePort'), 'utf8').split('\n')[0].trim(), targets = await (await fetch(`http://127.0.0.1:${port}/json/list`)).json();
  const page = await connect(targets.find((t) => t.type === 'page').webSocketDebuggerUrl);
  await page.send('Page.enable');
  await page.send('Runtime.enable');
  return page;
}

/** The browser itself and not its page: what its processes take, and its record of the frames. */
export async function browserOf({ profile }) {
  const [port, path] = readFileSync(join(profile, 'DevToolsActivePort'), 'utf8').split('\n').map((l) => l.trim());
  return connect(`ws://127.0.0.1:${port}${path}`);
}

async function connect(url) {
  const ws = new WebSocket(url);
  await new Promise((ok, fail) => { ws.onopen = ok; ws.onerror = fail; });
  let id = 0;
  const waiting = new Map();
  const listeners = new Set();
  ws.onmessage = (m) => {
    const msg = JSON.parse(m.data);
    if (msg.id && waiting.has(msg.id)) {
      const { ok, fail } = waiting.get(msg.id);
      waiting.delete(msg.id);
      if (msg.error) fail(new Error(msg.error.message)); else ok(msg.result);
    } else for (const l of listeners) l(msg);
  };
  // Without this a browser that went away leaves every question open, and the script ends without a word.
  ws.onclose = () => { for (const { fail } of waiting.values()) fail(new Error('Edge closed the connection')); waiting.clear(); };
  const send = (method, params = {}) => new Promise((ok, fail) => {
    if (ws.readyState !== WebSocket.OPEN) { fail(new Error('Edge is not connected')); return; }
    const n = ++id;
    // A headless window now and then never draws the frame a picture waits for.
    const late = setTimeout(() => { waiting.delete(n); fail(new Error(`Edge did not answer ${method}`)); }, 30000);
    waiting.set(n, { ok: (v) => { clearTimeout(late); ok(v); }, fail: (e) => { clearTimeout(late); fail(e); } });
    ws.send(JSON.stringify({ id: n, method, params }));
  });
  const evaluate = async (expression) => {
    const r = await send('Runtime.evaluate', { expression, awaitPromise: true, returnByValue: true });
    if (r.exceptionDetails) throw new Error(r.exceptionDetails.exception?.description ?? r.exceptionDetails.text);
    return r.result.value;
  };
  const size = async (width, height, mobile) => {
    await send('Emulation.setDeviceMetricsOverride', { width, height, deviceScaleFactor: 1, mobile });
    await send('Emulation.setTouchEmulationEnabled', mobile ? { enabled: true, maxTouchPoints: 5 } : { enabled: false });
  };
  const go = async (url) => {
    const loaded = new Promise((ok) => {
      const l = (msg) => { if (msg.method === 'Page.loadEventFired') { listeners.delete(l); ok(); } };
      listeners.add(l);
    });
    await send('Page.navigate', { url });
    await Promise.race([loaded, sleep(20000)]);
    // The start picture lies over the page for its first two seconds, and nothing under it can be pressed.
    await until(`!document.getElementById('start')`, 'the start picture to go');
  };
  const shot = async (optimizeForSpeed = false) => Buffer.from((await send('Page.captureScreenshot', { format: 'png', optimizeForSpeed })).data, 'base64');
  /** Waits until the expression is true, or throws with the label. */
  const until = async (expression, label, ms = 15000, every = 100) => {
    for (let t = 0; t < ms; t += every) {
      if (await evaluate(expression)) return;
      await sleep(every);
    }
    throw new Error(`timed out: ${label}`);
  };
  /** Hands every event of Edge to this function. */
  const on = (listener) => listeners.add(listener);
  return { send, on, evaluate, size, go, shot, until, connected: () => ws.readyState === WebSocket.OPEN, close: () => ws.close() };
}

export { ended, gone, over, sleep };
