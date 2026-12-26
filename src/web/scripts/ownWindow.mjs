// The built program with a window of its own, on a desktop no screen shows: its splash and its window are really drawn there, and nothing comes over
// what the pilot does. The page in that window is driven, so no second page asks the program for the same things. Used by fullFlight.mjs and firstStart.mjs.
// Another run with real windows on this PC spoils the times of both: the lock of the full test run is held while one is open.
import { spawn } from 'node:child_process';
import { existsSync, mkdirSync, rmdirSync } from 'node:fs';
import { join } from 'node:path';
import { pageOf, sleep } from './edge.mjs';
import { startProgram } from './views.mjs';

const LOCK = 'C:/dev/waypoint-fulltest.lock';
/** What stood on the desktop, from the first moment: "splash" once the splash is seen, "window" once the program's own is; ends with the window. */
const WATCHER = `Add-Type -TypeDefinition @'
using System; using System.Collections.Generic; using System.Runtime.InteropServices; using System.Text;
public static class Desk {
  delegate bool Each(IntPtr w, IntPtr p);
  [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr OpenDesktop(string name, uint flags, bool inherit, uint access);
  [DllImport("user32.dll")] static extern bool EnumDesktopWindows(IntPtr desk, Each each, IntPtr p);
  [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr w, StringBuilder text, int most);
  [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr w);
  static IntPtr desk = IntPtr.Zero;
  public static string[] Titles(string name) {
    var all = new List<string>();
    if (desk == IntPtr.Zero) desk = OpenDesktop(name, 0, false, 0x0041);
    if (desk != IntPtr.Zero) EnumDesktopWindows(desk, (w, p) => { if (IsWindowVisible(w)) { var t = new StringBuilder(200); GetWindowText(w, t, 200); all.Add(t.ToString()); } return true; }, IntPtr.Zero);
    return all.ToArray();
  }
}
'@
'ready'
$name = [Console]::In.ReadLine(); $splash = $false
for ($i = 0; $i -lt 6000; $i++) {
  $all = [Desk]::Titles($name)
  if (-not $splash -and $all -contains 'wayPoint is starting') { $splash = $true; 'splash' }
  if ($all -contains 'wayPoint') { 'window'; break }
  Start-Sleep -Milliseconds 5
}`;

/**
 * Starts the program as `startProgram` does, and gives the page of its window. `before` is run in the page before anything of it. `came`: what was on
 * the desktop, in its order. `faults`: what the page threw. `stop` ends the program and everything of it.
 */
export async function openOwn({ before = '', ...how } = {}) {
  try { mkdirSync(LOCK); } catch { throw new Error(`${LOCK} is there: another run has real windows open. Try again once it is gone.`); }
  let program, page, watcher;
  const stop = async () => {
    page?.close();
    watcher?.kill();
    await program?.stop();
    rmdirSync(LOCK);
  };
  try {
    const came = [], faults = [];
    let ready;
    const waits = new Promise((ok) => { ready = ok; });
    watcher = spawn('powershell.exe', ['-NoProfile', '-NonInteractive', '-EncodedCommand', Buffer.from(WATCHER, 'utf16le').toString('base64')], { stdio: ['pipe', 'pipe', 'ignore'], windowsHide: true });
    watcher.stdout.on('data', (text) => { for (const word of String(text).split(/\s+/).filter(Boolean)) if (word === 'ready') ready(); else came.push(word); });
    await waits;
    program = await startProgram({ aside: true, started: (pid) => watcher.stdin.write(`wayPoint-test-${pid}\n`), ...how });
    const profile = join(program.data, 'replay', 'app-profile', 'EBWebView');
    for (let i = 0; i < 150 && !existsSync(join(profile, 'DevToolsActivePort')); i++) await sleep(200);
    for (let i = 0; i < 100 && !came.includes('window'); i++) await sleep(100);
    // The window's page is there once the program's own address stands in it; one from before is gone by then.
    for (let i = 0; i < 100 && !page; i++) {
      const one = await pageOf({ profile }).catch(() => null);
      if (one && await one.evaluate(`location.href.startsWith(${JSON.stringify(program.url)}) && document.readyState === 'complete'`).catch(() => false)) page = one; else { one?.close(); await sleep(200); }
    }
    if (!page) throw new Error('the window of the program shows no page');
    page.on(({ method, params }) => { if (method === 'Runtime.exceptionThrown') faults.push(params.exceptionDetails.exception?.description ?? params.exceptionDetails.text); });
    await page.send('Runtime.enable');
    // As in front of the pilot: a page that nobody has before them reads no lists.
    await page.send('Emulation.setFocusEmulationEnabled', { enabled: true });
    if (before) await page.send('Page.addScriptToEvaluateOnNewDocument', { source: before });
    await page.go(program.url);
    return { program, page, came, faults, stop };
  } catch (e) { await stop(); throw e; }
}

/** In the page: the first control under the selector that can be pressed and holds the text. */
export const found = (selector, text = '') => `[...document.querySelectorAll(${JSON.stringify(selector)})].find((x) => !x.disabled && x.getAttribute('aria-disabled') !== 'true' && x.checkVisibility() && x.textContent.includes(${JSON.stringify(text)}))`;
