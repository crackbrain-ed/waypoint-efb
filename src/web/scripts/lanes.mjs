// The places of a check, dealt to lanes that run side by side: each lane has a program, an Edge and folders of its own, and all of them make one result.
import { freemem } from 'node:os';
import { startEdge, tidy } from './edge.mjs';
import { LANDED, namesOf } from './linePlaces.mjs';
import { LANDING, STANDING, startProgram } from './views.mjs';

const GB = 1024 ** 3;
/** Lanes where none are asked for; the memory one takes, and what stays free for the rest of the PC, in GB. */
export const MOST = 6, EACH = 1.2, SPARE = 2;

/** As many as asked for, but none without work, and no more than the free memory holds: on a PC that swaps, more lanes are slower. */
export function lanesFor({ asked = MOST, work, free = freemem() / GB }) {
  const wish = Number(asked);
  if (!Number.isInteger(wish) || wish < 1) throw new Error(`--lanes ${asked}: a number from 1 on`);
  const wanted = Math.max(1, Math.min(wish, work)), lanes = Math.max(1, Math.min(wanted, Math.floor((free - SPARE) / EACH)));
  return { lanes, says: `${lanes} ${lanes === 1 ? 'lane' : 'lanes'}${lanes < wanted ? ` and not ${wanted}` : ''}: ${free.toFixed(1)} GB of memory is free` };
}

/** What was found, over all lanes. Of each place at most `most` problems are written. */
export function tally({ most = Infinity, print = console.log } = {}) {
  const sum = {
    passed: 0, failed: 0,
    say(ok, name, problems = []) {
      if (ok) sum.passed++; else sum.failed++;
      print([`${ok ? 'ok  ' : 'FAIL'} ${name}`, ...problems.slice(0, most).map((p) => `  ${p}`), ...problems.length > most ? [`  … ${problems.length - most} more`] : []].join('\n'));
    },
  };
  return sum;
}

/** Whether a lane takes another place: not with so little memory free, but the last one goes on. */
export const goesOn = ({ free, running }) => free >= SPARE || running <= 1;

/** What `names` lacks of all places, or of those of `only`. `out` gives the reason of a place that is left out on purpose; without one it is forgotten. */
export function leftOut({ names, only, out = () => undefined }) {
  const missing = namesOf(only).map(([name]) => name).filter((name) => !names.includes(name));
  return { forgotten: missing.filter((name) => !out(name)), says: missing.filter((name) => out(name)).map((name) => `left out: ${name}, ${out(name)}`) };
}

/**
 * Deals `names` to `lanes`: a lane that is free takes the next one. `parts` come first, each in a lane it shares with nothing: `run` is done once, or
 * `names` are looked at one after the other. `open` starts a lane, `lane` gives what looks at one place in it. A lane that ends early and a place nobody
 * spoke of are failures. Gives how many lanes ended for want of memory: what they had left goes to the others.
 */
export async function deal({ names, lanes, open, lane, parts = [], say, free = () => freemem() / GB }) {
  const all = [...parts.flatMap((part) => part.names ?? []), ...names], first = parts.map((part) => ({ ...part, names: part.names && [...part.names] })), common = { names: [...names] }, spoken = new Set();
  let running = lanes, ended = 0;
  /** What is left goes back in the same step, so that no lane that is still there misses it. */
  const givesUp = (part) => {
    if (goesOn({ free: free(), running })) return false;
    if (part && part !== common) first.unshift(part);
    running--;
    ended++;
    return true;
  };
  /** A program that does not start with little memory free is tried again. */
  const started = async (part) => {
    for (let tries = 5; ; tries--) {
      const before = free();
      try { return await open(part); } catch (e) {
        if (Math.min(before, free()) >= SPARE || !tries) throw e;
        if (givesUp(part)) return null;
      }
    }
  };
  /** Gives whether the lane is to end. */
  const through = async (part, what) => {
    let own;
    try {
      own = await started(part);
      if (!own) return true;
      if (part.run) await part.run(own);
      else {
        const look = await lane(own);
        while (part.names.length) {
          const name = part.names.shift();
          await look(name, (...found) => { spoken.add(name); say(...found); });
          own.alive();
          if (part.names.length && givesUp(part)) return true;
        }
      }
      own.alive();
    } catch (e) {
      say(false, `${what} ended early`, [e.message]);
      if (part === common) { running--; return true; }
    } finally { await own?.stop(); }
    return (first.length > 0 || common.names.length > 0) && givesUp();
  };
  await Promise.all(Array.from({ length: lanes }, async (_, i) => {
    for (let part; (part = first.shift() ?? (common.names.length ? common : undefined));) if (await through(part, part.what ?? `lane ${i + 1}`)) return;
    running--;
  }));
  const silent = all.filter((name) => !spoken.has(name));
  if (all.length) say(!silent.length, `${all.length} places dealt, ${all.length - silent.length} looked at`, silent.map((name) => `no lane looked at ${name}`));
  return ended;
}

/**
 * The same on the built program: `names` are held against the list of places, `apart` is what is done once. `url` names a program that runs already: there
 * is one lane then, and its flight is not flown to its end. `edge` starts another Edge that ends with the lane. Gives words for the last line of the run.
 */
export async function inLanes({ asked, exe, url, names: given, only, out = () => undefined, lane, apart, say }) {
  const names = given.filter((name) => !url || !LANDED.test(name));
  const { forgotten, says: left } = leftOut({ names, only, out: (name) => out(name) ?? (url && LANDED.test(name) ? 'the program runs already' : undefined) });
  for (const line of left) console.log(line);
  if (forgotten.length) say(false, `${forgotten.length} places were not dealt`, forgotten);
  const after = names.filter((name) => LANDED.test(name)), parts = [...apart ? [{ what: 'what is done once', run: apart }] : [], ...after.length ? [{ what: 'the flight that has landed', names: after, flight: LANDING }] : []];
  const { lanes, says } = lanesFor({ asked: url ? 1 : asked, work: names.length - after.length + parts.length }), watched = tidy();
  console.log(says);
  const open = async ({ flight = STANDING }) => {
    const program = url ? { url, ended: () => false, stop: async () => {} } : await startProgram({ ...flight, exe, started: (pid, data) => watched({ pid, profile: data }) }), edges = [];
    const edge = async (options) => { const one = await startEdge({ ...options, started: watched }); edges.push(one); return one; };
    const stop = async () => { for (const one of edges) await one.stop(); await program.stop(); };
    const alive = () => { if (program.ended()) throw new Error('its program is gone'); if (!edges[0].page.connected()) throw new Error('its Edge is gone'); };
    try { return { program, page: (await edge()).page, edge, alive, stop }; } catch (e) { await stop(); throw e; }
  };
  const ended = await deal({ lanes, open, names: names.filter((name) => !LANDED.test(name)), lane, parts, say });
  return ended ? `; ${ended} ${ended === 1 ? 'lane' : 'lanes'} ended early: less than ${SPARE} GB of memory was free` : '';
}
