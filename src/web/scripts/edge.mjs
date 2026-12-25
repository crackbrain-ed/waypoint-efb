// A headless Edge driven over the DevTools protocol, with nothing but Node: used by the responsive check and the screenshots.
import { spawn } from 'node:child_process';
import { existsSync, mkdirSync, mkdtempSync, readFileSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';

const edgePaths = [
  process.env.WAYPOINT_EDGE,
  'C:\\Program Files (x86)\\Microsoft\\Edge\\Application\\msedge.exe',
  'C:\\Program Files\\Microsoft\\Edge\\Application\\msedge.exe',
].filter(Boolean);

const sleep = (ms) => new Promise((r) => setTimeout(r, ms));

/** Stops a program and waits until it has exited, so its files are free; at most ten seconds. */
async function ended(child) {
  if (child.exitCode !== null || child.signalCode !== null) return;
  const exited = new Promise((ok) => child.once('exit', ok));
  child.kill();
  await Promise.race([exited, sleep(10000)]);
}

/** Deletes a folder a program used; a file still held is tried again for a few seconds, then left with a word. */
function gone(folder) {
  try { rmSync(folder, { recursive: true, force: true, maxRetries: 10, retryDelay: 300 }); } catch (e) { console.log(`left ${folder}: ${e.message}`); }
}

/** Starts Edge headless with a fresh profile and returns a page to drive. `cookies` off: it keeps none, and no page's storage. */
export async function startEdge({ cookies = true, args = [] } = {}) {
  const exe = edgePaths.find((p) => existsSync(p));
  if (!exe) throw new Error('Microsoft Edge was not found; set WAYPOINT_EDGE to msedge.exe');
  const profile = mkdtempSync(join(tmpdir(), 'wp-edge-'));
  if (!cookies) {
    mkdirSync(join(profile, 'Default'));
    writeFileSync(join(profile, 'Default', 'Preferences'), JSON.stringify({ profile: { default_content_setting_values: { cookies: 2 } } }));
  }
  const child = spawn(exe, ['--headless=new', '--remote-debugging-port=0', `--user-data-dir=${profile}`, '--no-first-run',
    '--no-default-browser-check', '--disable-extensions', '--hide-scrollbars', '--force-device-scale-factor=1', ...args, 'about:blank'],
  { stdio: 'ignore' });
  const portFile = join(profile, 'DevToolsActivePort');
  let port;
  for (let i = 0; i < 100 && !port; i++) {
    await sleep(100);
    if (existsSync(portFile)) port = readFileSync(portFile, 'utf8').split('\n')[0].trim();
  }
  if (!port) { child.kill(); throw new Error('Edge did not open its debugging port'); }
  const page = await pageOf({ profile });
  const stop = async () => {
    page.close();
    await ended(child);
    gone(profile);
  };
  return { page, stop, profile, pid: child.pid };
}

/** Ends this Edge and removes its profile also when the script itself is stopped from outside: a small process of its own waits for that. */
export function tidy({ profile, pid }) {
  const waits = `const { existsSync, rmSync } = require('node:fs'), [profile, pid] = process.argv.slice(1);
    process.stdin.resume().on('error', () => {}).on('close', () => {
      // The script has ended as it should: nothing is left to do.
      if (!existsSync(profile)) return;
      try { process.kill(Number(pid)); } catch {}
      let left = 20;
      const again = () => { try { rmSync(profile, { recursive: true, force: true }); } catch { if (left--) setTimeout(again, 500); } };
      setTimeout(again, 500);
    });`;
  const other = spawn(process.execPath, ['-e', waits, profile, String(pid)], { detached: true, windowsHide: true, stdio: ['pipe', 'ignore', 'ignore'] });
  other.unref();
  other.stdin.unref();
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
  return { send, on, evaluate, size, go, shot, until, close: () => ws.close() };
}

export { ended, gone, sleep };
