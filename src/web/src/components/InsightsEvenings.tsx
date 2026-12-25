import { blockText, byKind, caughtText, dayName, dayText, measure, PIECE_WORDS, plural, untold } from '../insights.ts';
import type { Insights } from '../state.ts';
import { formatTime } from '../viewModel.ts';
import { Bars, Timeline } from './Chart.tsx';
import { Panel } from './InsightsShell.tsx';

const ORDER = ['tool', 'pilot', 'waypoint', 'unknown'] as const;
const SHARE = { tool: 'waiting for a tool', pilot: 'of your own time', waypoint: "of wayPoint's own steps", unknown: 'not told apart' };

export function InsightsEvenings({ view }: { view: Insights }) {
  const { evenings, today } = view;
  const { last, caught } = evenings;
  const shares = !last ? '' : ORDER.map((kind) => {
    const minutes = Math.round(last.pieces.filter((p) => p.kind === kind).reduce((n, p) => n + p.to - p.from, 0));
    return minutes ? `${minutes} min ${SHARE[kind]}` : '';
  }).filter(Boolean).join(', ');
  const title = last ? `${dayName(last.date, today)}, from Dispatch to pushback` : 'From Dispatch to pushback';
  const latest = evenings.bars.findIndex((b) => b.latest);
  const trendReady = view.flights >= 5 && evenings.bars.length >= 2;
  const each = evenings.bars.map((b) => `${dayText(b.date, today)}: ${blockText(b.minutes)}`).join('; ');
  const rolling = evenings.bars.at(-1)?.median;
  const { median } = evenings;
  const left = untold(median);
  return (
    <>
      <Panel id="evening" title={title} icon="timer" sub={last ? `${blockText(last.minutes)}: ${shares}.` : 'No flight with a Start and a pushback yet.'}
        measure={['Evening timeline', measure(view, 'From pressing Start to off blocks, split by what was stored: wayPoint\'s own steps, waits for a tool until the flight was loaded, and your own time. Your own time is counted before a tool\'s wait when both run. What can\'t be told apart is called that.')]}>
        {last && (
          <Timeline pieces={byKind(last.pieces)} minutes={last.minutes} marks={last.newPlanAt} names={PIECE_WORDS}
            label={`Timeline from Start at ${formatTime(last.start)} to pushback at ${formatTime(last.pushback)}: ${shares}.`} />
        )}
      </Panel>
      <div className="wp-page__row wp-page__row--stretch">
        <Panel id="trend" title="Dispatch to pushback, last 20 evenings" icon="insights"
          sub={!trendReady || median.value === null ? undefined : `Your median is ${blockText(median.value)}${left && ` (${left})`}. A fact about your evenings, not part of any score.`}
          measure={['Dispatch to pushback', measure(view, 'Minutes from pressing Dispatch to off blocks, with the rolling median of the last 5.')]}>
          {trendReady ? (
            <Bars label={`Minutes from Dispatch to pushback for ${plural(evenings.bars.length, 'evening')}, as bars, with the rolling median. ${each}.${rolling != null ? ` The rolling median is now ${blockText(rolling)}.` : ''}`}
              latest={latest < 0 ? undefined : { at: latest, name: dayName(evenings.bars[latest].date, today) }}
              slots={evenings.bars.map((b) => dayText(b.date, today))} series={[{ name: 'An evening', values: evenings.bars.map((b) => b.minutes) }]}
              line={{ name: 'Rolling median, last 5', values: evenings.bars.map((b) => b.median) }} />
          ) : <p className="wp-panel__reason">{`A trend starts with your fifth flight and two evenings that can be told.${left && ` ${left}.`}`}</p>}
        </Panel>
        <Panel id="caught" title="What the checks caught" icon="ok"
          sub={caught.catches ? `Last 30 days: ${plural(caught.catches, 'catch', 'catches')} on ${plural(caught.days, 'evening')}.` : 'Last 30 days: nothing to report.'}
          measure={['Caught', measure(view, 'A check that found a difference before pushback, and each newer plan that was read.')]}>
          <ul className="wp-caught">
            {caught.items.map((item, i) => {
              const text = caughtText(item);
              return (
                <li className="wp-caught__item" key={i}>
                  <span className="wp-caught__when">{dayText(item.date, today)}</span>
                  <span className="wp-caught__what"><b>{text.title}</b>{text.detail && <span>{text.detail}</span>}</span>
                  <span className="wp-badge">{text.badge}</span>
                </li>
              );
            })}
          </ul>
        </Panel>
      </div>
    </>
  );
}
