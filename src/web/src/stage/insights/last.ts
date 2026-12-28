// The top of Insights: what was different on the last flight, its values beside what is usual, its evening and two notes; and what stands
// there before the first flight. The verdicts are the core's; here they become figures and sentences. What the recording does not hold says so.
import { dayText, plural, RUN_RULE } from '../../insights.ts';
import { homeNotes } from '../../insightsHome.ts';
import type { Account, Debrief, ImportedView, Insights, LogRow, Measure, MeasureId, UsualOfFlight } from '../../state.ts';
import { isOnline, networkOf } from '../../viewModel.ts';
import { flownRoute, plannedSay } from '../logbook.ts';
import { changedRule, tensRule } from './answers.ts';
import { chosenOf, type Chosen } from './chosen.ts';
import { measuredBy } from './measured.ts';
import { countSay, measures, standSay, stripOf, underUsual, USUAL_RULE, type Strip } from './measures.ts';
import { againstPlan, farthestOf, momentOf, slipOf, slipWords, whyNot, type Slip } from './slip.ts';
import { G_METHOD, leadUnit, limitSay, touchOf } from './touch.ts';

/** One flight as it was, whichever of the book it is. */
export interface Flown { row: LogRow; d: Debrief | null; last: { usual: UsualOfFlight; account: Account } | null }
/** What its words take from the book. `types`: how many there are, up to this flight. `waiting`: flights to be worked out. */
export interface Around { band: Insights['band']; types: number; waiting: number }

/** `landing`: it is the landing itself, as nothing was different or it can't be told. */
export interface Lead { figure: string | null; unit?: string; sign?: string; landing: boolean }
export interface LastFlight {
  id: string; head: string;
  lead: Lead;
  /** The line under the figure. It counts the same value. */
  say: string | null;
  /** Null: the core has no values of this flight. */
  strip: Strip | null;
  slip: Slip | null;
  /** The minute of the evening the aircraft stands at until it is moved. */
  stands: number | null;
  /** One of the values was pressed: it leads in the place of what was different. */
  chosen: Chosen | null;
  /** In the place of the evening. */
  noSlip: string | null;
  notes: { kind: 'good' | 'try'; name: string; text: string }[];
  /** The two ends, for the drawings. */
  ends: { from: string | null; to: string | null };
}

export const lastWords = { open: 'Open debrief', flight: 'Open this flight', unread: "The recording of this flight can't be read." };
export const stripWords = { label: 'The values of this flight', signs: { usual: 'your usual', flight: 'this flight', beyond: 'Beyond the strip:', earlier: ['an earlier flight', 'earlier flights'] as [string, string] } };

/** The landing, where nothing else leads. */
function landingLead(row: LogRow, view: Pick<Around, 'band'>): Lead {
  const touch = touchOf(row, view.band);
  if (!touch) return { figure: null, sign: 'Landing not recorded', landing: true };
  return { figure: touch.figure, unit: leadUnit(touch), landing: true };
}
/** Nothing stood out. Only a value that is told and has a usual can be inside it: a flight may lack the one, or the other. One under its usual is counted apart. */
function insideSay({ counted, measures: all }: UsualOfFlight): string {
  const told = all.filter((m) => m.value !== null).length;
  if (!told) return "wayPoint doesn't know any of its values.";
  if (!counted) return 'None of its values can be compared with a usual.';
  const which = counted === told ? 'told' : 'compared', under = all.flatMap((m) => underUsual(m) ?? []), inside = counted - under.length;
  const apart = under.map((u) => `${u.name} is ${u.word}`).join(', ');
  if (under.length && !inside) return `Of the values that can be ${which} none is inside your usual: ${apart}.`;
  if (under.length) return `${inside} of ${counted === all.length ? `${counted} values` : `the ${counted} values that can be ${which}`} ${inside === 1 ? 'is' : 'are'} inside your usual, ${apart}.`;
  if (counted === all.length) return `All ${counted} values inside your usual.`;
  return counted === 1 ? `The one value that can be ${which} is inside your usual.` : `All ${counted} values that can be ${which} are inside your usual.`;
}

/** What leads, the line under it, and the measure both speak of. */
function leadOf(row: LogRow, view: Around, last: Flown['last']): { lead: Lead; say: string | null; of: Measure | null } {
  const landing = { lead: landingLead(row, view), say: null, of: null };
  if (!last) return landing;
  const { usual, account } = last, of = usual.measures.find((m) => m.id === usual.stoodOut);
  if (of && of.value !== null) return { lead: { ...measures[of.id].lead(of.value, { exact: row.exact === true, word: row.word }), landing: false }, say: countSay(of, view.types), of };
  if (usual.ready && usual.waits) return { ...landing, say: view.waiting ? `What was different shows when your older flights are worked out: ${plural(view.waiting, 'flight')} to go.` : null };
  if (usual.ready) return { ...landing, say: insideSay(usual) };
  const { atStand, parts } = account, far = farthestOf(account), why = parts.find((p) => p.reason)?.reason;
  if (atStand === null || far === null) return { ...landing, say: why ? `wayPoint doesn't know the minutes against the plan. ${whyNot(why)}` : null };
  const [figure, unit] = standSay(atStand);
  return {
    lead: { figure, unit, landing: false },
    say: parts.every((p) => p.shown === 0) ? 'Every part was as planned.' : againstPlan(account, far), of: null,
  };
}

/** A soft or good landing went well, with its rate beside it. The rest is the core's notes, one of each at most. */
function notesOf(d: Debrief | null, row: LogRow, view: Around): LastFlight['notes'] {
  const touch = touchOf(row, view.band), landed = touch?.by === 'g' && touch.held ? `${touch.figure} G${touch.rate ? ` and ${touch.rate}` : ''}, a ${touch.word} landing.` : null;
  const notes = d ? homeNotes(d) : [], text = (kind: 'good' | 'try') => notes.find((n) => n.kind === kind)?.text;
  // The core's note on the landing would say it a second time.
  const well = [landed, landed && d?.notes.find((n) => n.kind === 'good')?.topic === 'inBand' ? null : text('good')].filter(Boolean).join(' '), aim = text('try');
  return [...(well ? [{ kind: 'good' as const, name: 'Went well.', text: well }] : []), ...(aim ? [{ kind: 'try' as const, name: 'To try.', text: aim }] : [])];
}

/** "10 Jan, XEXB to XEXA, XTWN", and the network where it was flown on one. `day` as the page says it. */
export const headOf = (day: string, row: LogRow, d: Debrief | null) =>
  [day, flownRoute(row), ...(row.plannedTo ? [plannedSay(row)!] : []), ...(row.aircraft ? [row.aircraft] : []), ...(isOnline(d?.start?.scenario) ? [`on ${networkOf(d?.start?.scenario)}`] : [])].join(', ');

const LANDING: readonly MeasureId[] = ['touchdown', 'point', 'centreline'];
/** The top of Insights and of a flight's own page. The recording may be missing: then the row of the logbook still says the landing. `pressed`: the value the pilot chose. */
export function heroOf({ row, d, last }: Flown, view: Around, day: string, book: Insights, pressed: MeasureId | null = null): LastFlight {
  const first = leadOf(row, view, last), m = last?.usual.measures.find((one) => one.id === pressed), chosen = m ? chosenOf(m, row, book, view.types) : null;
  const slipBy = ({ lead, say, of }: { lead: Lead; say: string | null; of: Measure | null | undefined }) =>
    (d?.figures.readable && last ? slipOf(d, last.account, last.usual.measures.find((one) => one.id === 'pushback'), { id: of?.id ?? null, value: of?.value ?? null, said: `${lead.figure} ${lead.unit}.`, under: say }) : null);
  const at = slipBy(first), own = m && chosen && slipBy({ ...chosen, of: m }), { lead, say } = chosen ?? first;
  // No part is filled beside a chosen value: it is not what is spoken of. One without a place on the way leaves the aircraft where it stood.
  const slip = own ? { ...own, farthest: null, signs: { ...slipWords.signs, mark: chosen!.name.toLowerCase() } } : at;
  const stands = (own && momentOf(own, LANDING.includes(m!.id), true)) ?? (at && momentOf(at, first.lead.landing));
  return {
    id: row.id, head: headOf(day, row, d), stands, chosen,
    lead, say, strip: last && stripOf(last.usual, row, view), slip, noSlip: slip ? null : lastWords.unread, notes: notesOf(d, row, view), ends: { from: row.from, to: row.to },
  };
}

/** Null without a flight. */
export function lastFlight(view: Insights, pressed: MeasureId | null = null): LastFlight | null {
  const row = view.logbook[0];
  return row ? heroOf({ row, d: view.home.latest, last: view.last?.id === row.id ? view.last : null }, { band: view.band, types: view.types.length, waiting: view.waiting }, `Last flight, ${dayText(row.date, view.today)}`, view, pressed) : null;
}

/** Before the first flight: what the scores will show, and what comes when. */
export const firstPage = {
  scores: { title: 'Your scores', none: 'Fly once and your landing, your approach and your flight against the plan show up here.' },
  coming: {
    title: 'What comes when',
    rows: [
      { when: 'After 1 flight', name: 'The evening beside its plan, your landing on the runway, told and met' },
      { when: 'After 10 on one type', name: 'Your usual, and one thing for the next flight. That one also after 20 in all' },
      { when: 'After 60 on one type', name: 'What has changed' },
    ],
  },
};
/** With an import and no flight of its own. */
export const importedSay = ({ onlineMinutes }: ImportedView) =>
  `${plural(Math.round(onlineMinutes / 60), 'hour')} online before your first flight with wayPoint. Imported history fills the calendar and the airport list; landings start with your first flight.`;

/** How the whole page is measured. */
export const howHome = (view: Insights) => ({
  link: 'How this is measured', title: 'Insights',
  measure: measuredBy(view, `${USUAL_RULE} ${tensRule} For the landing over all types it is from 20 landings. ${changedRule} `
    + 'For the next flight wayPoint names what was missed most often on your last 20 flights with the type you flew last, at least 3 times; under 10 flights on it, on the last 20 of all types. A goal of yours is counted on your last 20 flights of all types. '
    + `${RUN_RULE} Touchdown point and centreline are worked out from the recording and wayPoint's list of runways where the sim gave no place, and are then about. In the landing score they count only for flights from 1.0.16 on. ${G_METHOD} ${view.types.map((t) => limitSay(t.name ?? 'Type not told', t.limit)).join(' ')}`.trim(), { footer: true }),
});
