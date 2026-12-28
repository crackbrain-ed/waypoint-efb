// The places of a check, dealt to lanes that run side by side: each lane has a program, an Edge and folders of its own, and all of them make one result.
import { freemem } from 'node:os';
import { startEdge, tidy } from './edge.mjs';
import { STANDING, startProgram } from './views.mjs';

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

/**
 * Deals `names` to `lanes`: a lane that is free takes the next one. `open` starts a lane, `lane` gives what looks at one place in it and says what it
 * found; `apart` is what is done once, first and in a lane that no place shares. A lane that ends early and a place nobody spoke of are failures.
 */
export async function deal({ names, lanes, open, lane, apart, say }) {
  const left = [...names], spoken = new Set();
  const inOne = async (run, what) => {
    let own;
    try {
      own = await open();
      await run(own);
      own.alive();
    } catch (e) { say(false, `${what} ended early`, [e.message]); } finally { await own?.stop(); }
  };
  await Promise.all(Array.from({ length: lanes }, async (_, i) => {
    if (apart && !i) await inOne(apart, 'what is done once');
    if (left.length) await inOne(async (own) => {
      const look = await lane(own);
      while (left.length) {
        const name = left.shift();
        await look(name, (...all) => { spoken.add(name); say(...all); });
        own.alive();
      }
    }, `lane ${i + 1}`);
  }));
  const silent = names.filter((name) => !spoken.has(name));
  if (names.length) say(!silent.length, `${names.length} places dealt, ${names.length - silent.length} looked at`, silent.map((name) => `no lane looked at ${name}`));
}

/** The same on the built program. `url` names one that runs already: there is one lane then. `edge` starts another Edge that ends with the lane. */
export async function inLanes({ asked, exe, url, ...how }) {
  const { lanes, says } = lanesFor({ asked: url ? 1 : asked, work: how.names.length + (how.apart ? 1 : 0) }), watched = tidy();
  console.log(says);
  const open = async () => {
    const program = url ? { url, ended: () => false, stop: async () => {} } : await startProgram({ ...STANDING, exe, started: (pid, data) => watched({ pid, profile: data }) }), edges = [];
    const edge = async (options) => { const one = await startEdge({ ...options, started: watched }); edges.push(one); return one; };
    const stop = async () => { for (const one of edges) await one.stop(); await program.stop(); };
    const alive = () => { if (program.ended()) throw new Error('its program is gone'); if (!edges[0].page.connected()) throw new Error('its Edge is gone'); };
    try { return { program, page: (await edge()).page, edge, alive, stop }; } catch (e) { await stop(); throw e; }
  };
  await deal({ lanes, open, ...how });
}
