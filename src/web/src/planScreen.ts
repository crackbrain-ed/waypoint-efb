// What the plan says against the flight as it was typed and against the filing, and its waypoints as rows.
import type { AheadItem, Section } from './flightScreen.ts';
import type { Network, RoutePlace, Snapshot } from './state.ts';
import { altitudeText, formatNumber, formatTime, hasPlan, isAirline, networkOf } from './viewModel.ts';

const side = (label: string, icon: string, code: string) => ({ label, icon, code });

function differ(s: Snapshot): Section | null {
  const flight = s.flight!;
  const { plan, start, checks = [] } = flight;
  if (!start || !plan) return null;
  const open = { what: 'open', words: isAirline(start.scenario) ? 'Open vAMSYS' : 'Open SimBrief' } as const;
  const again = { what: 'read', words: 'Read the plan again' } as const;
  const tonights = checks.find((c) => c.id === 'tonights');
  if (tonights?.state === 'differs') {
    const fromDiffers = plan.from !== start.from;
    const [theirs, mine] = fromDiffers ? [plan.from, start.from] : [plan.to, start.to ?? ''];
    return {
      title: `Plan goes ${fromDiffers ? 'from' : 'to'} ${theirs}. You typed ${mine}.`,
      sides: [
        side(`The plan in SimBrief, made ${formatTime(plan.madeAt)}`, 'route', theirs),
        side(`You typed at Start, ${formatTime(start.at)}`, 'pencil', mine),
      ],
      line: `Use the plan's airport makes this flight ${plan.from} to ${plan.to}. ${isAirline(start.scenario) ? "Open vAMSYS takes you back to your airline's site" : `Open SimBrief takes you back to plan ${start.from} to ${start.to}`}.`,
      actions: [{ what: 'useAirports', words: "Use the plan's airport" }, open, again],
    };
  }
  const at = checks.find((c) => c.id === 'atOrigin');
  if (at?.state === 'differs' && at.distanceNm !== null) {
    const away = `${formatNumber(at.distanceNm)} nm from ${plan.from}`;
    return {
      title: `Your aircraft is ${away}. The plan starts there.`,
      sides: [side('Your aircraft, in the sim', 'sim', away), side('The plan in SimBrief', 'route', plan.from)],
      line: `Load the ${plan.aircraftIcao ?? 'aircraft'} at ${plan.from} in the World Map. wayPoint sees it as soon as the flight loads.`,
      actions: [],
    };
  }
  return null;
}

/** A differing filing: what was filed beside what the plan says, one sentence for each difference. */
function filingDiffer(network: Network, madeAt: string, net: string) {
  const { filing } = network;
  const [first] = filing.differences;
  const title = filing.differences.map((d) => `Filed ${d.filed}. The plan says ${d.planned}.`).join(' · ');
  const at = filing.filedAt ? `, ${formatTime(filing.filedAt)}` : '';
  return {
    title,
    sides: [
      { label: `Filed on ${net}${at}${filing.callsign ? ` as ${filing.callsign}` : ''}`, icon: 'radio-tower', code: first.filed, plain: true },
      { label: `The plan in SimBrief, made ${formatTime(madeAt)}`, icon: 'route', code: first.planned, plain: true },
    ],
    line: filing.same ? 'Airports, alternate, aircraft and route are the same.' : '',
  };
}

function filingSection(s: Snapshot): Section | null {
  const { plan, checks = [], network, active } = s.flight!;
  // Once the flight has moved the checks are the frozen ones: the filing may have been corrected since, and the
  // read is no longer made.
  if (active || !plan || !network?.filing.differences.length || !checks.some((c) => c.id === 'filing' && c.state === 'differs')) return null;
  return {
    ...filingDiffer(network, plan.madeAt, networkOf(s.flight?.start?.scenario)),
    actions: [{ what: 'filingRead', words: 'Check again', disabled: network.filing.reading }],
  };
}

/** One at a time: the plan before the filing. */
export const overFlight = (s: Snapshot): Section | null => (hasPlan(s.flight?.start?.scenario) ? differ(s) ?? filingSection(s) : null);

export const fixItems = (place: RoutePlace): AheadItem[] => place.upcoming.map((fix) => ({
  icon: fix.ident === 'TOC' ? 'stage-cruise' : fix.ident === 'TOD' ? 'stage-descent' : 'waypoint',
  name: fix.ident === 'TOC' ? 'Top of climb' : fix.ident === 'TOD' ? 'Top of descent' : fix.ident,
  note: fix.altitudeFt === null ? 'On the plan route' : `Plan ${altitudeText(fix.altitudeFt, fix.altitudeFt)!.text}`,
  when: `${formatNumber(fix.distanceNm)} nm`, min: fix.minutes === null ? undefined : `${Math.round(fix.minutes)} min`,
}));
