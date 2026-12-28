// The built program on the example flight, for every run that needs it, on the small cores.
import { spawn, spawnSync } from 'node:child_process';
import { existsSync, mkdirSync, mkdtempSync, readdirSync, statSync, writeFileSync } from 'node:fs';
import { createServer } from 'node:net';
import { tmpdir } from 'node:os';
import { dirname, join, relative, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';
import { ended, gone, over, sleep } from './edge.mjs';

const root = resolve(dirname(fileURLToPath(import.meta.url)), '..', '..', '..');

const given = new Set();
/** Never one twice, and below those Windows gives out by itself (49152 on), so that nobody takes it before the program does. */
async function freePort() {
  for (;;) {
    const port = 20000 + Math.floor(Math.random() * 20000);
    if (given.has(port)) continue;
    given.add(port);
    const s = createServer();
    if (await new Promise((ok) => { s.once('error', () => ok(false)).listen(port, '127.0.0.1', () => s.close(() => ok(true))); })) return port;
  }
}

/** The example flight in its cruise, where nothing changes for 40 minutes: a page that is read early shows what one read late shows. */
export const STANDING = { from: 1240, speed: 0.1 };
/** Shortly before its landing: the debrief is there within half a minute, and stays. */
export const LANDING = { from: 2400, speed: 20 };

const DRAWN = ['skylines.js', 'app-icons', 'wallpapers', 'line'].map((f) => `design-system/${f}`);
/** The newest of the files a build is made of. The scripts of this folder, the tests and the kept pictures are none of them. */
const newest = (...parts) => parts.flatMap((folder) => statSync(join(root, folder)).isFile() ? [join(root, folder)] : readdirSync(join(root, folder), { recursive: true, withFileTypes: true })
  .filter((f) => f.isFile() && !/[\\/](node_modules|dist|bin|obj|scripts|testing|gallery-shots)([\\/]|$)/.test(f.parentPath) && !/\.(test\.m?[jt]s|md)$/.test(f.name))
  .map((f) => join(f.parentPath, f.name))).reduce((last, file) => { const at = statSync(file).mtimeMs; return at > last.at ? { at, file } : last; }, { at: 0 });
/** A check of an older program says nothing of today's: it stops, and names the file that is newer. */
function current(folder) {
  for (const [made, ...from] of [
    ['WayPoint.App.dll', 'src/WayPoint.App'], ['WayPoint.Core.dll', 'src/WayPoint.Core'],
    ['wwwroot/index.html', 'src/web', ...DRAWN], ['wwwroot/tablet/index.html', 'src/web', ...DRAWN], ['tablet-package/waypoint-toolbar/manifest.json', 'tablet'],
  ]) {
    const { at, file } = newest(...from);
    if (!existsSync(join(folder, made)) || statSync(join(folder, made)).mtimeMs < at) throw new Error(`the built program is older than ${relative(root, file)}: run dotnet.exe build first`);
  }
}

/** The cores a run and what it starts may use: on the fast ones four starts of the program fell over, on these none. Why is not proven. */
export const CORES = 0xFFFF00;
let bound = false;
/** Puts this run on those cores; every program it starts from then on is on them too. A PC that has none of them stays as it is. */
export function onSmallCores() {
  if (bound) return;
  bound = true;
  const said = spawnSync('powershell.exe', ['-NoProfile', '-NonInteractive', '-Command',
    `$p = Get-Process -Id ${process.pid}; $m = [int64]$p.ProcessorAffinity -band ${CORES}; if ($m) { $p.ProcessorAffinity = [IntPtr]$m }; 'done'`], { windowsHide: true, encoding: 'utf8' });
  if (!said.stdout?.includes('done')) throw new Error(`the run could not be put on the small cores: ${said.stderr}`);
}

/**
 * Starts the built program on the example flight. `settings` is added to the pilot's, `logbook` is full, or empty without one.
 * `port` starts it where one ran before. `speed` and `from` say how fast the flight goes and at which second it starts, `fixture` which one it is, `more` what else the
 * program is started with. `settings` null: an empty profile, as on the first start. `seen`: its window is drawn on the screen, and answers DevTools.
 * `aside`: as `seen`, on a desktop no screen shows, so nothing comes over what the pilot does: its splash and its window are drawn there. `started` is told its process id and its folder at once.
 */
export async function startProgram({ exe: named, settings = {}, logbook = 'full', port, speed = 20, from = 0, seen = false, fixture: flight = join(root, 'tests', 'fixtures', 'example-flight.jsonl'), more = [], aside = false, started } = {}) {
  onSmallCores();
  const exe = named ?? join(root, 'src', 'WayPoint.App', 'bin', 'x64', 'Debug', 'net10.0-windows', 'win-x64', 'WayPoint.App.exe');
  if (!existsSync(exe)) throw new Error(`${exe} is not there: run dotnet.exe build first`);
  if (!named) current(dirname(exe));
  const data = mkdtempSync(join(tmpdir(), 'wp-responsive-'));
  // First run done, with example identities only: the places are what is checked, not the wizard.
  mkdirSync(join(data, 'replay'), { recursive: true });
  if (settings) writeFileSync(join(data, 'replay', 'settings.json'), JSON.stringify({
    stored: true, scenarios: ['vamsysVatsim', 'vamsysOffline', 'simbriefVatsim', 'simbriefOffline', 'justFly'], tools: {},
    simBrief: { kind: 'username', value: 'examplepilot' }, vatsim: { value: '1000001' }, airline: { address: 'https://va.example.com' },
    defaults: 1, ...settings,
  }));
  port ??= await freePort();
  const launcher = join(root, 'tests', 'WayPoint.WindowRounds', 'bin', 'Debug', 'net10.0-windows', 'win-x64', 'WayPoint.WindowRounds.exe');
  if (aside && !existsSync(launcher)) throw new Error(`${launcher} is not there: run dotnet.exe build tests/WayPoint.WindowRounds first`);
  const child = spawn(aside ? launcher : exe, [...(aside ? ['hidden', exe] : []), '--sim', 'fake', '--fixture', flight, '--speed', String(speed), '--from', String(from),
    '--port', String(port), '--data', data, ...(logbook ? ['--logbook', logbook] : []), ...more],
  { stdio: 'ignore', env: { ...process.env, ...((seen || aside) && { WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS: '--remote-debugging-port=0' }), ...(!seen && { WAYPOINT_TEST_UNSEEN_WINDOWS: aside ? 'drawn' : '1' }) } });
  started?.(child.pid, data);
  const url = `http://127.0.0.1:${port}/`;
  const stop = async () => {
    // The launcher's own program goes with it.
    if (aside && child.exitCode === null) spawnSync('taskkill', ['/PID', String(child.pid), '/T', '/F'], { windowsHide: true, stdio: 'ignore' });
    await ended(child);
    await gone(data);
  };
  for (let i = 0; i < 150; i++) {
    if (over(child)) { await stop(); throw new Error(`the program ended as it started, with ${child.exitCode}: its port ${port} may be taken`); }
    try { if ((await fetch(url)).ok) break; } catch { /* not up yet */ }
    await sleep(200);
  }
  return {
    url,
    folder: dirname(exe),
    data,
    pid: child.pid,
    ended: () => over(child),
    stop,
  };
}
