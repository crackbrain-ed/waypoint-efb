// Where each value of today's flight page stands on the new one, stage by stage, by its id in the maps. today.test.ts holds it to both pages:
// a value of today without a row fails, and so does a row whose value is not in the drawing.
import type { StageId } from '../state.ts';

export interface TodayRow {
  /** Its ids in the maps. It is found under any of them. */
  wires: readonly string[];
  /** On the screen, on the line, or only in a list one press away. */
  at: 'screen' | 'line' | 'list';
  /** The task that shows it, while it can't be seen yet. */
  until?: string;
  /** Left out while the reading is old: what it compares is of now. */
  freshOnly?: true;
  /** In the list of the stage while the aircraft can't be placed and its value is gone. */
  aside?: true;
}
type Rows = Record<string, TodayRow>;

/** By where it stands today: a value, the line under it, a row beside the band, the weather box, the drawing, a gate. */
const everywhere: Rows = {
  'gate off': { wires: ['line.times'], at: 'line' },
  'gate to': { wires: ['line.times'], at: 'line' },
  'gate toc': { wires: ['line.times'], at: 'line' },
  'gate tod': { wires: ['line.times'], at: 'line' },
  'gate ld': { wires: ['line.times'], at: 'line' },
  'gate on': { wires: ['line.times'], at: 'line' },
  // Seen, an estimate or the plan's, and how late: the list of the stop.
  'about a gate': { wires: ['line.stop.more'], at: 'list' },
};
const speed: Rows = { 'value groundSpeed': { wires: ['air.gs'], at: 'screen' } };
const inTheAir: Rows = {
  'value altitude': { wires: ['air.level'], at: 'screen' },
  'value autopilot': { wires: ['air.autopilot'], at: 'list' },
  'row air': { wires: ['more.air'], at: 'list' },
  'row flown': { wires: ['more.flown'], at: 'list' },
  'row track': { wires: ['more.track'], at: 'list' },
  'drawing ias': { wires: ['air.ias'], at: 'screen' },
};
const windAloft: Rows = { 'value wind': { wires: ['air.wind'], at: 'screen' }, 'under wind': { wires: ['more.wind.nose'], at: 'list', freshOnly: true } };
const here: Rows = { 'here windHere': { wires: ['air.wind'], at: 'screen' }, 'here airHere': { wires: ['more.oat'], at: 'list' } };
// The weather of the airport is the foot's.
const report: Rows = {
  'value wind': { wires: ['wx.wind'], at: 'screen', until: 'E12' },
  'value qnh': { wires: ['wx.metar'], at: 'screen', until: 'E12' }, 'under qnh': { wires: ['wx.metar'], at: 'screen', until: 'E12' },
};
const reportWind: Rows = { 'under wind': { wires: ['wx.wind'], at: 'screen', until: 'E12' } };
const departure: Rows = {
  'value runway': { wires: ['std.rwy'], at: 'screen' },
  'under runway': { wires: ['more.rwy.note'], at: 'list' },
};
const arrival: Rows = {
  'row landingFuel': { wires: ['more.fuel.landing'], at: 'list' },
  'row alternate': { wires: ['more.alternate'], at: 'list' },
  'value flaps': { wires: ['air.flaps'], at: 'list' },
};
const runwayDrawn: Rows = { 'drawing runway': { wires: ['std.rwy', 'air.run'], at: 'screen', aside: true }, 'drawing wind': { wires: ['more.wind.nose'], at: 'list', freshOnly: true } };

export const flightToday: Partial<Record<StageId, Rows>> = {
  prepare: {
    ...everywhere, ...departure, ...report,
    'value windHere': { wires: ['more.wind.sim'], at: 'list' },
    'under windHere': { wires: ['more.wind.sim'], at: 'list' },
    'value temperature': { wires: ['wx.metar'], at: 'screen', until: 'E12' },
    'drawing boarding': { wires: ['std.pax'], at: 'screen' },
    'drawing fuel': { wires: ['std.fuel'], at: 'screen' },
    'drawing cargo': { wires: ['std.cargo'], at: 'screen' },
    'say stand': { wires: ['say.text'], at: 'screen' },
    // The plan and its checks are the steps before the flight.
    'value cruiseLevel': { wires: ['dis.facts'], at: 'screen', until: 'E7' },
    'value blockFuel': { wires: ['dis.facts'], at: 'screen', until: 'E7' },
    'row trip': { wires: ['dis.facts'], at: 'screen', until: 'E7' },
    'row landingFuel': { wires: ['dis.facts'], at: 'screen', until: 'E7' },
    'row alternate': { wires: ['dis.facts'], at: 'screen', until: 'E7' },
    'row first': { wires: ['dis.facts'], at: 'screen', until: 'E7' },
    'row checks': { wires: ['dis.facts'], at: 'screen', until: 'E7' },
  },
  taxiOut: {
    ...everywhere, ...departure, ...report, ...reportWind, ...runwayDrawn,
    'value windHere': { wires: ['txo.wind'], at: 'screen' },
    'under windHere': { wires: ['txo.wind'], at: 'screen' },
    'value squawk': { wires: ['txo.squawk'], at: 'screen' },
    'under squawk': { wires: ['more.squawk.sent'], at: 'list' },
    'value flaps': { wires: ['air.flaps'], at: 'list' },
    'row taxiTime': { wires: ['more.taxi'], at: 'list' },
    'row level': { wires: ['more.cruise'], at: 'list' },
    'row tow': { wires: ['more.fuel.tow'], at: 'list' },
    'row first': { wires: ['more.first'], at: 'list' },
  },
  climb: {
    ...everywhere, ...inTheAir, ...speed, ...windAloft, ...here,
    'under altitude': { wires: ['more.cruise'], at: 'list' },
    'value verticalSpeed': { wires: ['air.vs'], at: 'screen' },
    'value flaps': { wires: ['air.flaps'], at: 'list' },
    'row fuelHere': { wires: ['air.fuel'], at: 'screen' },
    'row toGo': { wires: ['more.togo.in'], at: 'list' },
    'drawing here': { wires: ['air.level.plan'], at: 'screen' },
    'drawing top': { wires: ['more.cruise'], at: 'list' },
  },
  cruise: {
    ...everywhere, ...inTheAir, ...speed, ...windAloft, ...here,
    'value toGo': { wires: ['air.togo'], at: 'screen' },
    'under toGo': { wires: ['more.togo.in'], at: 'list' },
    'under altitude': { wires: ['air.level.plan'], at: 'screen' },
    'value fuelHere': { wires: ['air.fuel'], at: 'screen' },
    'under fuelHere': { wires: ['more.fuel.landing'], at: 'list' },
    'row groundSpeed': { wires: ['air.gs'], at: 'screen' },
    'drawing mach': { wires: ['air.ias'], at: 'screen' },
    'say warning': { wires: ['say.text'], at: 'screen' },
    'drawing points': { wires: ['air.next'], at: 'list' },
  },
  descent: {
    ...everywhere, ...inTheAir, ...windAloft, ...arrival, ...report,
    // Without a report the wind is the aircraft's own.
    'value wind': { wires: ['air.wind'], at: 'screen' }, 'under wind': { wires: ['more.wind.nose'], at: 'list', freshOnly: true },
    'under altitude': { wires: ['more.level.off'], at: 'list', freshOnly: true },
    'value verticalSpeed': { wires: ['air.vs'], at: 'screen' },
    'under verticalSpeed': { wires: ['air.gs'], at: 'screen' },
    'value runway': { wires: ['air.run'], at: 'screen', aside: true },
    'under runway': { wires: ['more.rwy.note'], at: 'list' },
    'drawing points': { wires: ['air.next'], at: 'list' },
  },
  approach: {
    ...everywhere, ...inTheAir, ...speed, ...arrival, ...report, ...reportWind, ...runwayDrawn,
    'value windHere': { wires: ['air.wind'], at: 'screen' },
    'under windHere': { wires: ['air.wind'], at: 'screen' },
    'under altitude': { wires: ['air.vs'], at: 'screen' },
    'also altitude': { wires: ['more.vs.three'], at: 'list', freshOnly: true },
  },
  taxiIn: {
    ...everywhere,
    'value landingRate': { wires: ['txi.land'], at: 'screen' },
    'value g': { wires: ['txi.land'], at: 'screen' },
    'value blockTime': { wires: ['more.block'], at: 'list' },
    'under blockTime': { wires: ['more.block'], at: 'list' },
    'value airTime': { wires: ['more.airTime'], at: 'list' },
    'under airTime': { wires: ['more.airTime'], at: 'list' },
    'value flaps': { wires: ['air.flaps'], at: 'list' },
    'row trip': { wires: ['more.fuel.trip'], at: 'list' },
    'row touchdownWind': { wires: ['more.touch.wind'], at: 'list' },
    'row taxiIn': { wires: ['more.taxi'], at: 'list' },
    'row flown': { wires: ['more.flown'], at: 'list' },
  },
};
