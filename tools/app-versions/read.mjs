// Makes app-versions.json, the list of the newest versions: reads each source once and carries on the list of the day before.
//   node tools/app-versions/read.mjs --out <file> --old <the list of the day before>
//   node tools/app-versions/read.mjs --out <file> --first-run
// Prints one line for each source that failed, "<id> <reason>", and nothing else. A list that can't be made is not written, and the run ends with 1.
// A token in GITHUB_TOKEN is sent to GitHub's API; it works without one.
import { readFileSync, renameSync, writeFileSync } from 'node:fs';
import { pathToFileURL } from 'node:url';
import { parseArgs } from 'node:util';

export const REASONS = ['notReached', 'tooLarge', 'noVersion', 'misfit', 'redirect'];
/** The versions the list keeps for one app, newest last. */
export const KEEP = 10;
export const TIME_LIMIT = 20_000;
export const SIZE_LIMIT = 512 * 1024;
/** The only host that is asked, and that gets the token. */
export const HOST = 'https://api.github.com/';
const CLIENT = 'wayPoint app versions (+https://github.com/crackbrain-ed/waypoint-efb)';

const THREE_NUMBERS = /^(0|[1-9]\d{0,3})(\.(0|[1-9]\d{0,3})){2}$/;

/** The tag of a finished release. A draft or a pre-release is never taken. */
const tag = (release) => (release.draft === false && release.prerelease === false ? release.tag_name : null);
/** The "Version" of a small JSON file that GitHub hands over as base64. */
const versionInFile = (file) => (file.encoding === 'base64' ? JSON.parse(Buffer.from(file.content, 'base64').toString('utf8')).Version : null);

/**
 * The ids are those of known-apps.json. `take` finds the version in the answer; nothing else of the answer is used, least of all an address.
 * `cut` is what stands before the number, `fits` is what the number must look like.
 */
export const SOURCES = [
  {
    id: 'any2gsx', take: versionInFile, cut: '', fits: THREE_NUMBERS,
    address: 'https://api.github.com/repos/Fragtality/Any2GSX/contents/Installer/Payload/version.json?ref=master',
  },
  {
    id: 'simtoolkitpro', take: tag, cut: 'v', fits: THREE_NUMBERS,
    address: 'https://api.github.com/repos/simtoolkitpro/stkp-client-releases/releases/latest',
  },
  {
    id: 'fsltl', take: tag, cut: '', fits: THREE_NUMBERS,
    address: 'https://api.github.com/repos/FSLiveTrafficLiveries/FSLTL_Injector_Releases/releases/latest',
  },
];

/** Why no list was made. Its text is always one written here, never one of an answer or of an error. */
export class NotMade extends Error {}

class Failed extends Error {
  constructor(reason) {
    super(reason);
    this.reason = reason;
  }
}

/** The cells of every table row, however it is written. What stands in a comment or a code block is no row. */
const rowsOf = (terms) => terms.replace(/<!--[\s\S]*?(-->|$)/g, '').replace(/^ *(```|~~~)[\s\S]*?(^ *\1|$(?![\s\S]))/gm, '').split(/\r?\n/)
  .filter((line) => line.includes('|')).map((line) => line.trim().replace(/^\|/, '').split('|').map((cell) => cell.trim()));

/** Every source is on the one host and has one row in sources.md, with the verdict "ok" for the very address that is read. */
export function allowed(sources, terms) {
  const rows = rowsOf(terms);
  for (const { id, address } of sources) {
    if (!address.startsWith(HOST)) throw new NotMade(`${id} is not on the host that may be asked.`);
    const own = rows.filter((row) => row[0].replace(/[*_`~]/g, '').trim() === id);
    if (own.length !== 1 || own[0][1] !== 'ok' || own[0][2] !== address) throw new NotMade(`${id} has no row with "ok" for its address in sources.md.`);
  }
}

/** The text of one answer, by one request. Nothing is followed. */
async function textOf(address, get, token) {
  const headers = { 'user-agent': CLIENT, ...(token && { authorization: `Bearer ${token}` }) };
  try {
    const answer = await get(address, { redirect: 'manual', headers, signal: AbortSignal.timeout(TIME_LIMIT) });
    if (answer.status !== 200) {
      await answer.body?.cancel();
      throw new Failed(answer.status >= 300 && answer.status < 400 ? 'redirect' : 'notReached');
    }
    const parts = [];
    let size = 0;
    for await (const part of answer.body ?? []) {
      size += part.length;
      // Leaving the loop ends the download.
      if (size > SIZE_LIMIT) throw new Failed('tooLarge');
      parts.push(part);
    }
    return Buffer.concat(parts).toString('utf8');
  } catch (error) {
    throw error instanceof Failed ? error : new Failed('notReached');
  }
}

async function versionOf({ address, take, cut, fits }, get, token) {
  const text = await textOf(address, get, token);
  let found;
  try {
    found = take(JSON.parse(text));
  } catch { /* An answer of another shape holds no version. */ }
  if (typeof found !== 'string' || !found) throw new Failed('noVersion');
  if (!found.startsWith(cut) || !fits.test(found.slice(cut.length))) throw new Failed('misfit');
  return found.slice(cut.length);
}

export function compare(a, b) {
  const [left, right] = [a, b].map((version) => version.split('.').map(Number));
  for (let i = 0; i < Math.max(left.length, right.length); i++) {
    const difference = (left[i] ?? 0) - (right[i] ?? 0);
    if (difference) return Math.sign(difference);
  }
  return 0;
}

/** The versions seen lately, after `version` was read today. Higher ones were taken back and go. */
export function seenWith(seen, version, today) {
  const kept = seen.filter((entry) => compare(entry.version, version) <= 0);
  if (!kept.length || compare(kept.at(-1).version, version) < 0) kept.push({ version, day: today });
  return kept.slice(-KEEP);
}

const isDay = (day) => typeof day === 'string' && /^\d{4}-\d\d-\d\d$/.test(day) && !Number.isNaN(Date.parse(day)) && new Date(day).toISOString().startsWith(day);
const isVersion = (version) => typeof version === 'string' && version.length <= 24 && /^\d{1,9}(\.\d{1,9})*$/.test(version);
const isObject = (value) => value !== null && typeof value === 'object' && !Array.isArray(value);
const holds = (value, ...keys) => isObject(value) && Object.keys(value).sort().join() === keys.sort().join();

/** Whether this is a list: only ids, versions and days, the versions rising and the days not falling. A list without an app is none. */
export function isList(list) {
  if (!holds(list, 'made', 'apps') || !isDay(list.made) || !isObject(list.apps)) return false;
  const apps = Object.entries(list.apps);
  return apps.length > 0 && apps.every(([id, app]) => /^[a-z0-9]{1,40}$/i.test(id)
    && holds(app, 'version', 'seen') && Array.isArray(app.seen) && app.seen.length >= 1 && app.seen.length <= KEEP
    && app.seen.every((entry, i) => holds(entry, 'version', 'day') && isVersion(entry.version) && isDay(entry.day) && entry.day <= list.made
      && (i === 0 || (compare(app.seen[i - 1].version, entry.version) < 0 && app.seen[i - 1].day <= entry.day)))
    && app.seen.at(-1).version === app.version);
}

/** The new list and what failed. `old` is the list of the day before; only a first run may be without it. */
export async function make({ sources = SOURCES, terms, old, firstRun = false, today, get, token }) {
  allowed(sources, terms);
  if (!firstRun && !isList(old)) throw new NotMade('The list of the day before is broken.');
  const list = { made: today, apps: {} };
  const failed = [];
  for (const source of sources) {
    let app = old?.apps[source.id];
    try {
      const seen = seenWith(app?.seen ?? [], await versionOf(source, get, token), today);
      app = { version: seen.at(-1).version, seen };
    } catch (error) {
      if (!(error instanceof Failed)) throw error;
      failed.push({ id: source.id, reason: error.reason });
    }
    if (app) list.apps[source.id] = app;
  }
  if (!isList(list)) throw new NotMade('The new list does not have the shape of a list.');
  return { list, failed };
}

function oldList(file) {
  try {
    return JSON.parse(readFileSync(file, 'utf8'));
  } catch {
    throw new NotMade('The list of the day before could not be read.');
  }
}

function options(args) {
  try {
    const { values } = parseArgs({ args, options: { out: { type: 'string' }, old: { type: 'string' }, 'first-run': { type: 'boolean' } } });
    if (values.out && (values.old === undefined) === Boolean(values['first-run'])) return values;
  } catch { /* An option it does not know is told like a missing one. */ }
  throw new NotMade('Call it with --out <file>, and with either --old <file> or --first-run.');
}

/** The whole run; gives the exit code. */
export async function main(args, { get = fetch, token = process.env.GITHUB_TOKEN, termsFile = new URL('sources.md', import.meta.url), today = new Date().toISOString().slice(0, 10), say = console.log, complain = console.error } = {}) {
  try {
    const { out, old, 'first-run': firstRun } = options(args);
    const terms = readFileSync(termsFile, 'utf8');
    const { list, failed } = await make({ terms, old: firstRun ? undefined : oldList(old), firstRun, today, get, token });
    // Whole or not at all, also when --out is the old list.
    writeFileSync(`${out}.tmp`, `${JSON.stringify(list, null, 2)}\n`);
    renameSync(`${out}.tmp`, out);
    for (const { id, reason } of failed) say(`${id} ${reason}`);
    return 0;
  } catch (error) {
    complain(error instanceof NotMade ? error.message : 'The list could not be made.');
    return 1;
  }
}

if (process.argv[1] && import.meta.url === pathToFileURL(process.argv[1]).href) process.exitCode = await main(process.argv.slice(2));
