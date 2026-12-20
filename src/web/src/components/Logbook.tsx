import { blockText, dayText, numberText } from '../insights.ts';
import type { Band, Insights, LogRow, ScoreSummary } from '../state.ts';
import { Dash } from './Dash.tsx';
import { Icon } from './Icon.tsx';
import { Route } from './InsightsAirports.tsx';

const Score = ({ score }: { score: ScoreSummary }) => (
  <span className="wp-logbook__num" title={score.state === 'none' ? 'none of its parts could be measured' : undefined}>
    {score.state === 'scored' ? score.number : score.state === 'partsOnly' ? 'Parts only' : 'No score'}
  </span>
);

/** Where a landing rate stands against the healthy band (design review 17): a word with a mark, never colour alone. */
export function bandOf(rate: number, band: Band): { kind: 'soft' | 'in' | 'firm' | 'hard'; words: string } {
  if (rate < band.from) return { kind: 'soft', words: 'outside your band' };
  if (rate <= band.to) return { kind: 'in', words: 'in your band' };
  return { kind: rate <= 600 ? 'firm' : 'hard', words: 'outside your band' };
}

function Row({ row, today, band, onOpen }: { row: LogRow; today: string; band: Band; onOpen: (id: string) => void }) {
  const mark = row.rate === null ? null : bandOf(row.rate, band);
  return (
    <a className="wp-logbook__row" href="#" onClick={(e) => { e.preventDefault(); onOpen(row.id); }}>
      <span className="wp-logbook__date">{dayText(row.date, today)}</span>
      <Route from={row.from} to={row.to} />
      <span className="wp-logbook__ac">{row.aircraft ?? 'Type not told'}<small>{[row.registration, row.callsign].filter(Boolean).join(' · ')}</small></span>
      <span className="wp-logbook__num">{row.blockMinutes === null ? <Dash why="not recorded" /> : blockText(row.blockMinutes)}</span>
      <span className="wp-logbook__num">{row.rate === null ? <Dash why="not recorded" /> : <>{numberText(row.rate)}<small>ft/min</small>
        <span className="wp-band-mark" data-band={mark!.kind}>{mark!.kind === 'in' ? 'in band' : 'outside'}</span></>}</span>
      <Score score={row.landing} />
      <span className="wp-logbook__trail"><Icon name="chevron-right" /></span>
    </a>
  );
}

/** One row per flight, newest first; a row opens its stored debrief. */
export function Logbook({ view, onOpen }: { view: Insights; onOpen: (flightId: string) => void }) {
  return (
    <section className="wp-panel" aria-label="Flights">
      <div className="wp-logbook">
        <div className="wp-logbook__head" aria-hidden="true">
          <span>Date</span><span>Route</span><span>Aircraft</span><span className="wp-logbook__num">Block time</span>
          <span className="wp-logbook__num">Landing</span><span className="wp-logbook__num">Score of 100</span><span />
        </div>
        {view.logbook.map((row) => <Row row={row} today={view.today} band={view.band} onOpen={onOpen} key={row.id} />)}
      </div>
    </section>
  );
}
