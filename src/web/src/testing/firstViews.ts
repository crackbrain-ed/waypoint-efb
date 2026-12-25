// The first start as the page is given it, by the views of the gallery's scene. Every plugin, app and name is invented.
import type { PluginCatalogue, SetupView, Snapshot } from '../state.ts';
import { flowsCatalogue, flowsSetup } from './flowsViews.ts';
import { load } from './snapshots.ts';

export interface FirstView { snapshot: Snapshot; view: SetupView; catalogue: PluginCatalogue; device: boolean; /** The question that is asked, by its title's press of Next. */ at: 'apps' | 'name' | 'ways' | 'airline' | 'planner' | 'network' | 'pin'; app?: string; pinSet?: boolean }

/** The titles of the questions, in their order; the first one counts the apps. */
export const QUESTION: Record<FirstView['at'], string> = { apps: '', name: 'What should wayPoint call you?', ways: 'How do you fly?', airline: "Your airline's site", planner: 'Your Example Plans name', network: 'Your ExNet ID', pin: 'A PIN' };
const APPS = ['wx', 'msfs2024', 'load', 'chat', 'track'];
/** What the core says before anything is chosen: the apps are found, and no tick, start or line knows of it yet. */
export function freshSetup(): SetupView {
  const v = flowsSetup();
  for (const all of Object.values(v.flows!)) {
    for (const l of all) if (APPS.includes(l.id) && l.control) Object.assign(l, { byWayPoint: false, does: 'You start it', control: { ...l.control, on: false } });
    // One that comes with the sim has a line only once it is ticked.
    all.splice(0, all.length, ...all.filter((l) => l.id !== 'load' && l.id !== 'x-1'));
  }
  const own = v.apps!.groups.find((g) => g.id === 'own')!;
  own.apps = [];
  return {
    ...v, toolsChosen: false, scenarios: [], featured: null, featuredAt: null, callMe: null, identifier: null, simbrief: 'none', proof: null, proofProblem: null, vatsimId: null, vatsim: 'none', airlineSite: null, airline: 'none', bookForMe: true,
    detected: APPS.map((id) => ({ id, found: true, via: id === 'msfs2024' ? 'Steam' : id === 'load' ? 'starts with the sim' : null })), tools: APPS.map((id) => ({ id, found: true, ticked: false })) as SetupView['tools'],
    starting: { on: true, tools: [] }, closing: { on: false, tools: [] },
  } as SetupView;
}
/** What the core says after the found apps are ticked. */
export function ticked(v: SetupView, ids: readonly string[] = APPS): SetupView {
  const full = flowsSetup(), flows = structuredClone(full.flows!);
  for (const all of Object.values(flows)) all.splice(0, all.length, ...all.filter((l) => l.id !== 'x-1' && (!APPS.includes(l.id) || ids.includes(l.id) || l.place)));
  return { ...v, toolsChosen: true, flows, tools: APPS.map((id) => ({ id, found: true, ticked: ids.includes(id) })) as SetupView['tools'], starting: { on: true, tools: full.starting.tools.filter((t) => ids.includes(t.id)) } };
}
/** None of the plugins' apps is on this PC, and the pilot has none of their own. */
export function without(v: SetupView, scanned = true): SetupView {
  const flows = Object.fromEntries(Object.entries(v.flows!).map(([id, all]) => [id, all.map((l) => (APPS.includes(l.id) ? { ...l, state: 'missing', control: null } : l))]));
  return { ...v, flows: flows as SetupView['flows'], detected: v.detected.map((d) => ({ ...d, found: false, via: null })), tools: v.tools.map((t) => ({ ...t, found: false })), apps: { ...v.apps!, scanned, groups: [] } };
}

const snapshot = (): Snapshot => { const s = { ...load('sim-off'), sessions: undefined }; s.setup.stored = false; return s; };
const make = (at: FirstView['at'], change: Partial<SetupView> = {}, more: Partial<FirstView> = {}): FirstView => {
  const v: FirstView = { snapshot: snapshot(), view: { ...freshSetup(), ...change }, catalogue: flowsCatalogue(), device: false, at, ...more };
  if (v.device) {
    delete v.view.callMe;
    v.view.apps!.canChange = false;
  }
  return v;
};
const online = { scenarios: ['vamsysVatsim'] };
export const firstViews: Record<string, () => FirstView> = {
  apps: () => make('apps'),
  app: () => make('apps', {}, { app: 'chat' }),
  none: () => { const v = make('apps'); v.view = without(v.view); return v; },
  name: () => make('name'),
  ways: () => make('ways', online),
  airline: () => make('airline', online),
  planner: () => make('planner', { ...online, simbrief: 'saved', identifier: 'example-pilot', proof: { from: 'XEXA', to: 'XEXB', madeAt: '2026-01-10T10:00:30+00:00' } }),
  network: () => make('network', { ...online, simbrief: 'skipped' }),
  pin: () => make('pin', { ...online, simbrief: 'saved', identifier: 'example-pilot', vatsim: 'skipped' }),
  device: () => make('apps', {}, { device: true }),
};
