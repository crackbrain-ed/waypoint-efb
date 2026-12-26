// A run of the scripts puts itself, and with it every program it starts, on the PC's small cores. A PC without them stays as it is.
import assert from 'node:assert/strict';
import { execFileSync } from 'node:child_process';
import { test } from 'node:test';

test('a run keeps to the small cores, and so does what it starts', { skip: process.platform !== 'win32' && 'the cores are set on Windows' }, () => {
  const views = new URL('../scripts/views.mjs', import.meta.url).href;
  const script = `const { spawnSync } = await import('node:child_process'), { CORES, onSmallCores } = await import(${JSON.stringify(views)});
    const cores = () => Number(spawnSync('powershell.exe', ['-NoProfile', '-NonInteractive', '-Command', '[int64](Get-Process -Id $PID).ProcessorAffinity'], { encoding: 'utf8', windowsHide: true }).stdout);
    const before = cores(); onSmallCores(); console.log(JSON.stringify([CORES, before, cores()]));`;
  const [CORES, before, now] = JSON.parse(execFileSync(process.execPath, ['--input-type=module', '-e', script], { encoding: 'utf8', windowsHide: true }).trim().split('\n').at(-1)!) as number[];
  assert.equal(CORES, 0xFFFF00);
  assert.ok(before > 0);
  assert.equal(now, (before & CORES) || before);
});
