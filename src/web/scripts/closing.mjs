// Whether the faults planted at the end of a check run: always in a full run, and with --only where the check itself may have changed.
import { spawnSync } from 'node:child_process';
import { readFileSync } from 'node:fs';
import { posix } from 'node:path';
import { fileURLToPath } from 'node:url';
import { changed } from '../../../tools/tests/affected.mjs';

const ROOT = new URL('../../../', import.meta.url), BASE = 'origin/dev';
const git = (args) => spawnSync('git', args, { cwd: fileURLToPath(ROOT), encoding: 'utf8', maxBuffer: 1 << 28, windowsHide: true });

/** A script and every other one beside it that it reads, through others too. */
export function partsOf(script, read = (file) => readFileSync(new URL(file, ROOT), 'utf8')) {
  const all = new Set([script]);
  for (const one of all) for (const [, to] of read(one).matchAll(/\b(?:from|import)\s*\(?\s*['"](\.\/[^'"]+\.mjs)['"]/g)) all.add(posix.join(posix.dirname(one), to));
  return [...all];
}

/** `files` is what differs from dev, null when git can't tell. `says` is for the last line of the run. */
export function closing({ only, asked, script, files = changed(BASE, git), parts = partsOf(script) }) {
  const other = files?.filter((file) => parts.includes(file)) ?? [];
  const why = !only ? 'every place' : asked ? 'asked for' : !files ? `git can't tell what differs from ${BASE}` : other.length ? `the check differs from ${BASE} (${other.map((file) => posix.basename(file)).join(', ')})` : null;
  return why ? { runs: true, says: `the planted faults ran: ${why}` } : { runs: false, says: `the planted faults did NOT run: the check is that of ${BASE}; --planted runs them` };
}
