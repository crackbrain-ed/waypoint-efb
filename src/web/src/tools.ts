// How a tool is drawn and called, for every screen: what the core's catalogue says of it (GET /api/plugins?with=page). Until that is
// there a tool is a plain tile with its id. The sim and the step of starting are the page's own.
import { useSyncExternalStore } from 'react';
import type { CatalogueHelp, PluginCatalogue } from './state.ts';

export interface Tool { id: string; name: string; icon: string; tint: string; benefit: string }

export const SIM = 'msfs2024';
/** The run of starting itself: what "Start the rest" is at. */
const STARTING = 'starting';

/** What an ask is at while the core has not said it. */
const UNTOLD = 'untold';

const own: Tool[] = [
  { id: SIM, name: 'MSFS 2024', icon: 'sim', tint: 'slate', benefit: 'Position, stages and the tracking of your flight.' },
  { id: STARTING, name: 'wayPoint', icon: 'flows', tint: 'slate', benefit: '' },
  { id: UNTOLD, name: 'An app', icon: 'unknown', tint: 'slate', benefit: '' },
];

interface Known {
  tools: Map<string, Tool>;
  called: Map<string, string>;
  roles: Map<string, string>;
  helps: Map<string, CatalogueHelp>;
  scenarios: Map<string, { tools: string[]; airline?: string; planner?: string; network?: string; asks: Record<string, string> }>;
  asks: Record<string, string>;
}
const nothing = (): Known => ({ tools: new Map(own.map((t) => [t.id, t])), called: new Map(), roles: new Map(), helps: new Map(), scenarios: new Map(), asks: {} });

let known = nothing();
/** The questions asked so far, and the newest of them that was answered. */
let questions = 0, answered = 0;
/** The turn of a question that starts now, for its answer to be told with. */
export const asking = () => ++questions;
const listeners = new Set<() => void>();

/** Takes what the core said. An answer without the page's part changes nothing, nor does one to an older question than was answered last; null forgets it all. */
export function learn(catalogue: PluginCatalogue | null, turn = asking()) {
  const page = catalogue?.page;
  if (catalogue && !page || turn < answered) return;
  answered = turn;
  const next = nothing();
  if (catalogue && page) {
    // The page's own come first, then the plugins: nothing takes the place of one that is there.
    const add = (t: Tool) => { if (!next.tools.has(t.id)) next.tools.set(t.id, t); };
    for (const p of catalogue.plugins) if (!p.yours) add({ id: p.id, name: p.name, icon: p.icon ?? 'unknown', tint: p.tint ?? 'slate', benefit: p.benefit ?? '' });
    for (const t of page.tiles) add({ ...t, benefit: '' });
    for (const a of page.about) {
      if (a.role) next.roles.set(a.id, a.role);
      if (a.called) next.called.set(a.id, a.called);
      if (a.help) next.helps.set(a.id, a.help);
    }
    for (const { id, ...s } of page.scenarios) next.scenarios.set(id, s);
    next.asks = page.asks;
  }
  known = next;
  listeners.forEach((l) => l());
}

const subscribe = (listener: () => void) => {
  listeners.add(listener);
  return () => { listeners.delete(listener); };
};
/** Draws the page anew when the catalogue comes. */
export const useTools = () => useSyncExternalStore(subscribe, () => known);

/** The icon of an app that has no drawing of its own, by its group in the core's list of known apps. */
const groups: Record<string, string> = {
  weather: 'cloud', online: 'headset', atc: 'radio-tower', traffic: 'plane', airline: 'briefcase', charts: 'map',
  aircraft: 'hangar', controls: 'keyboard', tracking: 'eye', feel: 'gauge', recording: 'record',
};
export const groupIcon = (group: string): string => groups[group] ?? 'app';

/** Null for one the core does not name. */
export const knownTool = (id: string): Tool | null => known.tools.get(id) ?? null;

export const toolOf = (id: string): Tool => knownTool(id) ?? { id, name: id, icon: 'unknown', tint: 'slate', benefit: '' };

export const toolNames = (ids: string[]) => ids.map((id) => toolOf(id).name).join(', ');

/** What a sentence calls it. */
export const calledOf = (id: string): string => known.called.get(id) ?? toolOf(id).name;

/** What a plugin is on a flight, whatever has become of it. */
export type Role = 'airline' | 'planner' | 'network' | 'client' | 'tracker' | 'handling' | 'loading' | 'weather' | 'realFlights';
export const roleOf = (id: string) => known.roles.get(id) as Role | undefined;
/** The one with this role; an id that is nobody's while the core names none. */
export const withRole = (role: Role): string => [...known.roles].find(([, r]) => r === role)?.[0] ?? role;

/** The tools a scenario uses, in the order of its steps. */
export const toolsOf = (scenario: string): string[] => known.scenarios.get(scenario)?.tools ?? [];

/** The tool an ask is at; until the core says it, a plain one. */
export const toolOfAsk = (ask: string, scenario: string | null | undefined): string => {
  const asks = known.scenarios.get(scenario ?? '')?.asks ?? known.asks;
  return Object.hasOwn(asks, ask) ? asks[ask] : UNTOLD;
};

/** Who a scenario is flown for, who makes its plan and on which network; undefined for one the core does not name. */
export const flownWith = (scenario: string | null | undefined): { airline?: string; planner?: string; network?: string } | undefined => known.scenarios.get(scenario ?? '');

export const helpOf = (plugin: string): CatalogueHelp | null => known.helps.get(plugin) ?? null;
