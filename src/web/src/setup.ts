// The words and rows of the first run and Connections, from the setup the core sends.
import type { SetupView } from './state.ts';
import { SCENARIO, SITE } from './oldNames.ts';
import { roleOf, toolNames, toolOf, withRole, type Role } from './tools.ts';
import { hasPlan, isAirline, isOnline, nameOf, scenarioName } from './viewModel.ts';
import { formatTime, shortDate } from './wire/format.ts';

export type StepId = 'scenarios' | 'found' | 'identifiers' | 'pin';

/** What a scenario is for and what it needs. The tools it uses are the core's to say (toolsOf). */
export const scenarios = [
  { id: SCENARIO.airlineOnline, icon: 'ticket', who: 'You fly for a virtual airline, on the network.', needs: 'Needs your airline site, SimBrief name and VATSIM ID' },
  { id: SCENARIO.airlineOffline, icon: 'ticket', who: 'You fly for a virtual airline, alone.', needs: 'Needs your airline site and SimBrief name' },
  { id: SCENARIO.plannedOnline, icon: 'radio-tower', who: 'You fly on the network, without an airline.', needs: 'Needs your SimBrief name and VATSIM ID' },
  { id: SCENARIO.plannedOffline, icon: 'route', who: 'You fly alone and want a real plan.', needs: 'Needs your SimBrief name' },
  { id: 'justFly', icon: 'plane', who: 'Nothing planned. wayPoint tracks the flight.', needs: 'Needs nothing' },
];

export const madeText = (at: string) => `${shortDate(at)} ${formatTime(at)}`;

/** What the planner last answered for the saved identifier: the proof that it is the right one. */
export function proofLine(view: SetupView): { ok: boolean; text: string } | null {
  if (view.proofProblem) return { ok: false, text: view.proofProblem };
  const p = view.proof;
  return p ? { ok: true, text: `Latest plan there: ${p.from} to ${p.to}, made ${madeText(p.madeAt)}.` } : null;
}

const countWords = ['', 'one', 'two', 'three', 'four'];

/** "X will", "Both scenarios will", "All three scenarios will". */
export function waitingWords(using: string[]): string {
  return using.length === 1 ? `${scenarioName(using[0])} will`
    : using.length === 2 ? 'Both scenarios will' : `All ${countWords[using.length] ?? using.length} scenarios will`;
}

export const found = (view: SetupView) => view.detected.filter((d) => d.found);

export interface DoneRow { key: string; icon: string; tint?: string; title: string; meta: string; mono?: string; tiles?: string[]; tool?: string; skipped?: boolean; change: StepId | null }

const accountTile = (role: Role) => {
  const { id, icon, tint, name } = toolOf(withRole(role));
  return { tool: id, icon, tint, title: name };
};

export function doneRows(view: SetupView): DoneRow[] {
  const ticked = view.tools.filter((t) => t.ticked).map((t) => t.id);
  const rows: DoneRow[] = [
    { key: 'scenarios', icon: 'flows', title: 'Your scenarios', meta: view.scenarios.map(scenarioName).join(' · ') || 'None picked', change: 'scenarios' },
    { key: 'found', icon: 'app', title: `Found on this PC (${found(view).length})`, meta: toolNames(ticked), tiles: ticked, change: 'found' },
  ];
  if (view.scenarios.some(hasPlan)) {
    const waiting = view.scenarios.filter(hasPlan).map(scenarioName).join(' and ');
    const proof = proofLine(view);
    const saved = view.simbrief === 'saved';
    rows.push({
      key: SITE.planner, ...accountTile('planner'), change: 'identifiers', skipped: !saved,
      meta: saved ? `Saved${proof ? ` · ${proof.ok ? proof.text.replace(/^L/, 'l').replace(/\.$/, '') : proof.text}` : ''}`
        : `· ${waiting} ${view.scenarios.filter(hasPlan).length > 1 ? 'say' : 'says'} Finish setup for this scenario until you add it in Settings, Plugins`,
    });
  }
  if (view.scenarios.some(isOnline)) {
    const saved = view.vatsim === 'saved';
    const online = view.scenarios.filter(isOnline).map(scenarioName).join(' and ');
    rows.push({
      key: SITE.network, ...accountTile('network'), change: 'identifiers', skipped: !saved,
      mono: saved ? view.vatsimId ?? undefined : undefined,
      meta: saved ? 'Saved · ID ' : `· ${online} ${view.scenarios.filter(isOnline).length > 1 ? 'say' : 'says'} Finish setup for this scenario until you add it in Settings, Plugins`,
    });
  }
  if (view.scenarios.some(isAirline)) {
    const saved = view.airline === 'saved';
    const airline = view.scenarios.filter(isAirline).map(scenarioName).join(' and ');
    rows.push({
      key: 'airline', ...accountTile('airline'), title: `${nameOf('airline')} airline site`, change: 'identifiers', skipped: !saved,
      mono: saved ? siteHost(view.airlineSite) : undefined,
      meta: saved ? 'Saved · ' : `· ${airline} ${view.scenarios.filter(isAirline).length > 1 ? 'say' : 'says'} Finish setup for this scenario until you add it in Settings, Plugins`,
    });
  }
  const loading = ticked.find((id) => roleOf(id) === 'loading'), handling = ticked.find((id) => roleOf(id) === 'handling');
  if (loading && handling) {
    const { icon, tint, name } = toolOf(loading);
    rows.push({ key: 'loading', icon, tint, title: 'Fuel and boarding', meta: `${name} with ${toolOf(handling).name}, the one loader found`, change: null });
  }
  return rows;
}

/** The host of a saved airline address; the raw text when it cannot be read, so a page never throws on it. */
export function siteHost(site: string | null | undefined): string | undefined {
  if (!site) return undefined;
  try {
    return new URL(site).host;
  } catch {
    return site;
  }
}
