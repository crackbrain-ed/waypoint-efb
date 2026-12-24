// Where each value of today's flight page stands on the new one, stage by stage, by its id in the maps. today.test.ts holds it to both pages:
// a value of today without a row fails, and so does a row whose value is not in the drawing.

export interface TodayRow {
  /** Its ids in the maps. It is found under any of them. */
  wires: readonly string[];
  /** On the screen, on the line, or only in a list one press away. */
  at: 'screen' | 'line' | 'list';
  /** The task that shows it, while it can't be seen yet: a list can't be opened before that. */
  until?: string;
  /** Left out while the reading is old: what it compares is of now. */
  freshOnly?: true;
}
const LISTS = 'B4';

/** By where it stands today: a value, the line under it, a row beside the band, the weather box, the drawing, a gate. */
export const cruiseToday: Record<string, TodayRow> = {
  'value toGo': { wires: ['air.togo'], at: 'screen' },
  'under toGo': { wires: ['more.togo.in'], at: 'list', until: LISTS },
  'value altitude': { wires: ['air.level'], at: 'screen' },
  'under altitude': { wires: ['air.level.plan'], at: 'screen' },
  'value fuelHere': { wires: ['air.fuel'], at: 'screen' },
  'under fuelHere': { wires: ['more.fuel.landing'], at: 'list', until: LISTS },
  'value groundSpeed': { wires: ['air.gs'], at: 'screen' },
  'value wind': { wires: ['air.wind'], at: 'screen' },
  'under wind': { wires: ['more.wind.nose'], at: 'list', until: LISTS, freshOnly: true },
  'value autopilot': { wires: ['air.autopilot'], at: 'list', until: LISTS },
  'row groundSpeed': { wires: ['air.gs'], at: 'screen' },
  'row air': { wires: ['more.air'], at: 'list', until: LISTS },
  'row flown': { wires: ['more.flown'], at: 'list', until: LISTS },
  'row track': { wires: ['more.track'], at: 'list', until: LISTS },
  'here windHere': { wires: ['air.wind'], at: 'screen' },
  'here airHere': { wires: ['more.oat'], at: 'list', until: LISTS },
  'drawing ias': { wires: ['air.ias'], at: 'screen' },
  'drawing mach': { wires: ['air.ias'], at: 'screen' },
  'say warning': { wires: ['say.text'], at: 'screen' },
  // The points ahead come with the stages that fly to them.
  'drawing points': { wires: ['air.next'], at: 'line', until: 'E1' },
  'gate off': { wires: ['line.times'], at: 'line' },
  'gate to': { wires: ['line.times'], at: 'line' },
  'gate toc': { wires: ['line.times'], at: 'line' },
  'gate tod': { wires: ['line.times'], at: 'line' },
  'gate ld': { wires: ['line.times'], at: 'line' },
  'gate on': { wires: ['line.times'], at: 'line' },
  // Seen, an estimate or the plan's, and how late: the list of the stop.
  'about a gate': { wires: ['line.times'], at: 'list', until: 'E1' },
};
