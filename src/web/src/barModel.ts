// What the bar says on Fly while no flight holds the page. Pure.
import type { FlowLine, SessionSite, SetupView } from './state.ts';
import { roleOf, toolOf, type Role } from './tools.ts';
import { hasPlan, type ScenarioId } from './viewModel.ts';

/** `press` is the one button that helps beside Dispatch, or instead of it. */
export interface Bar { title: string; line: string; ready: boolean; press: 'flows' | { signIn: SessionSite } | null }

export interface FlyForm {
  scenario: ScenarioId; from: string; to: string; registration: string; callsign: string;
  /** wayPoint books this flight itself. */
  books: boolean;
  /** wayPoint makes the plan itself, or reads the one its own booking makes. */
  plans: boolean;
  /** The programs and apps Dispatch would start now; null while that is not read. */
  apps: number | null;
  /** The one thing missing from the form, in words; null when nothing is. */
  missing: string | null;
  /** Something the setup lacks for this scenario, in words. */
  setup: string | null;
  signedOut: SessionSite | null;
}

/** Their lines speak of something else than a start, as "report" does. */
const services: (Role | undefined)[] = ['airline', 'planner', 'network', 'handling', 'loading', 'tracker'];
const startsNothing = (id: string) => id === 'report' || services.includes(roleOf(id));

/** The programs and apps the flow starts. The tracker's line speaks of what wayPoint presses in it: whether it is started is read from the tools. */
export const startCount = (lines: FlowLine[] | undefined, starting: SetupView['starting'] | undefined) =>
  lines ? lines.filter((l) => l.byWayPoint && !startsNothing(l.id)).length
    + (starting?.on && lines.some((l) => roleOf(l.id) === 'tracker' && starting.tools.some((t) => t.id === l.id && t.start)) ? 1 : 0) : null;

function does(f: FlyForm): string {
  const steps = [f.books ? 'book' : null, hasPlan(f.scenario) && f.plans ? 'plan' : null].filter(Boolean) as string[];
  const start = f.apps === 0 ? null : f.apps === null ? 'start your apps' : `start ${f.apps} ${f.apps === 1 ? 'app' : 'apps'}`;
  const all = [...steps, start ?? (steps.length ? null : 'track the flight')].filter(Boolean) as string[];
  const said = all.length > 1 ? `${all.slice(0, -1).join(', ')} and ${all.at(-1)}` : all[0];
  return `${said[0].toUpperCase()}${said.slice(1)}. Everything happens here.`;
}

export function barFor(f: FlyForm): Bar {
  const route = f.from && f.to ? `${f.from} to ${f.to}` : f.from ? `From ${f.from}` : 'Your next flight';
  const title = [route, hasPlan(f.scenario) ? f.callsign : '', hasPlan(f.scenario) ? f.registration : ''].filter(Boolean).join(' · ');
  if (f.setup) return { title, line: f.setup, ready: false, press: 'flows' };
  if (f.missing) return { title, line: f.missing, ready: false, press: f.signedOut ? { signIn: f.signedOut } : null };
  return f.signedOut ? { title, line: `You are not signed in to ${toolOf(f.signedOut).name}.`, ready: true, press: { signIn: f.signedOut } }
    : { title, line: does(f), ready: true, press: null };
}
