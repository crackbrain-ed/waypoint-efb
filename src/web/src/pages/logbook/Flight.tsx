// The page of one flight: its top as on Insights, then what was told and met, the landing in parts and on the runway, its pauses, and the real flight.
import { useCallback, useRef, type MouseEvent, type ReactNode, type Ref } from 'react';
import { readingWords } from '../../reading.ts';
import { backTo, flightHead, flightHero, gapsOf, howFlight, realOf, runwayOf, runwayWords, scoreOf, toldRows, words, type Line } from '../../stage/insights/flight.ts';
import type { Debrief, FlightPage, Insights } from '../../state.ts';
import { Button } from '../../ui/base/Button.tsx';
import { Icon } from '../../ui/base/Icon.tsx';
import { Sentence } from '../../ui/base/Sentence.tsx';
import { RunwayView } from '../../ui/data/RunwayView.tsx';
import { ScoreBar } from '../../ui/data/ScoreBar.tsx';
import { EndSaid } from '../../ui/lib/endSaid.tsx';
import { useEndFix } from '../debrief/useEndFix.tsx';
import { Safe } from '../Safe.tsx';
import { Beside } from './Beside.tsx';
import { Hero } from './Hero.tsx';
import { Measured } from './Measured.tsx';
import type { TabProps } from './tab.ts';
import { useKept, useReading } from './useKept.ts';
import { useRead } from './useRead.ts';
import { useSteady } from './useSteady.ts';

interface Told { page: FlightPage; d: Debrief | null }

const Lines = ({ lines }: { lines: readonly Line[] }) => (
  <dl>{lines.map((l) => <div className="wl-page-insights-flight__line" key={l.id}><dt className="wl-page-insights-flight__told">{l.name}</dt><dd className="wl-page-insights-flight__text" data-quiet={l.quiet}>{l.text}</dd>{l.note && <dd className="wl-page-insights-flight__note">{l.note}</dd>}</div>)}</dl>
);
type Below = Told & { view: Insights };
/** One of two that stand beside each other. */
const Half = ({ id, title, wire, children, ...held }: { id: string; title: string; wire: string; children: ReactNode; ref?: Ref<HTMLElement>; onClick?: (e: MouseEvent) => void }) => (
  <section className="wl-page-insights-flight__half" aria-labelledby={id} data-v={wire} {...held}><h2 className="wl-page-logbook__title" id={id}>{title}</h2>{children}</section>
);

const Met = ({ page }: Below) => <Half id="flight-told" title={words.told} wire="fl.told"><Lines lines={toldRows(page)} /></Half>;

function Score({ page, d }: Below) {
  const score = scoreOf(page, d), [part, setPart] = useKept<string | null>('part', score.open), block = useRef<HTMLElement>(null), hold = useSteady(block);
  return (
    <Half id="flight-score" title={score.title} wire="fl.score" ref={block} onClick={hold}>
      <div>
        <ScoreBar number={score.none ? undefined : 'above'} none={score.none ?? ''} label={words.parts} parts={score.parts} head={words.partsHead} pick={{ value: part, press: 'fl.score.part', onPick: setPart }} />
        <Lines lines={[score.flight]} />
      </div>
    </Half>
  );
}

function Runway({ page, view }: Below) {
  const runway = runwayOf(page, view);
  return (
    <section className="wl-page-logbook__all wl-page-insights__section" aria-labelledby="flight-runway" data-v="fl.runway">
      <h2 className="wl-page-logbook__title" id="flight-runway">{words.runway}</h2>
      <RunwayView {...runwayWords} label={runway.label} landings={runway.landings} empty={runway.empty} />
      {runway.say && <p>{runway.say}</p>}
      {runway.wind && <p className="wl-page-logbook__quiet">{runway.wind}</p>}
    </section>
  );
}

function Gaps({ page }: Below) {
  const gaps = gapsOf(page);
  return (
    <Half id="flight-gaps" title={words.gaps} wire="fl.gaps">
      {gaps.say ? <p>{gaps.say}</p> : <Lines lines={gaps.rows} />}
      {gaps.older && <p className="wl-page-insights-flight__note">{gaps.older}</p>}
    </Half>
  );
}

function Real({ page }: Below) {
  const real = realOf(page);
  return (
    <Half id="flight-real" title={words.real} wire="fl.real">
      {real.who && <p className="wl-page-logbook__quiet">{real.who}</p>}
      {real.rows.length > 0 && (
        <table className="wl-page-insights-flight__table" aria-labelledby="flight-real">
          <thead><tr>{words.table.map((text, i) => <th className="wl-page-insights-flight__over" scope="col" key={text}>{i ? text : <span className="wl-said">{text}</span>}</th>)}</tr></thead>
          <tbody>{real.rows.map((r) => <tr key={r.id}><th className="wl-page-insights-flight__name" scope="row">{r.name}</th><td className="wl-page-insights-flight__cell"><b>{r.yours}</b></td><td className="wl-page-insights-flight__cell" data-quiet={r.missing || undefined}>{r.real}</td></tr>)}</tbody>
        </table>
      )}
      {real.sentences.map((text) => <p key={text}>{text}</p>)}
      {real.none && <p>{real.none}</p>}
    </Half>
  );
}

/** Each of them falls alone. `beside` stands between the runway and the gaps. */
const BELOW = { told: Met, score: Score, runway: Runway, gaps: Gaps, real: Real };
const Part = ({ id, ...told }: Below & { id: keyof typeof BELOW }) => { const Draw = BELOW[id]; return <Safe part={`flight.${id}`} on={told.page}><Draw {...told} /></Safe>; };

export default function Flight({ view, sub, from, up, open, beside, down, lost, flightPage, moments, debrief, actions, again: anew }: TabProps) {
  const id = sub.flight!;
  const read = useCallback(async (): Promise<Told | { none: string }> => {
    try {
      // The recording second: it then holds all that the page was worked out from. It may be missing, and the page stands on what the logbook keeps.
      const page = await flightPage(id);
      return { page, d: await debrief(id).catch(() => null) };
    } catch (e) {
      // Deleted, or never of this book: the core says so.
      if ((e as { code?: string }).code === 'no-flight') return { none: (e as Error).message };
      throw e;
    }
  }, [flightPage, debrief, id]);
  // Read again as older flights are worked out: they are what it is judged by.
  const newest = `${view.logbook[0]?.id} ${view.waiting}`, { told, failed, again } = useRead(read, newest), there = told && 'page' in told ? told : null, none = told && 'none' in told ? told.none : null;
  useReading(!told && !failed);
  const last = there && flightHero(there.page, there.d, view), turn = (to: string) => beside({ tab: 'logbook', flight: to });
  // Every figure counts it: the book is read again too.
  const fix = useEndFix(id, there?.d?.end ?? null, { actions, lost, again: () => { again(); anew(); } });
  return (
    <>
      <div className="wl-page-insights-flight">
        <div className="wl-page-insights-flight__way">
          <Button kind="link" icon="chevron-left" press="fl.back" onPress={up}>{backTo(from, view.logbook)}</Button>
          {there?.page.before && <Button kind="link" icon="chevron-left" press="fl.before" onPress={() => turn(there.page.before!)}>{words.before}</Button>}
          {there?.page.after && <Button kind="link" press="fl.after" onPress={() => turn(there.page.after!)}>{words.after}<Icon name="chevron-right" size={18} /></Button>}
        </div>
        <div className="wl-page-logbook">
          <Safe part="flight.top" on={there}><Hero id={id} of={(pressed) => there && flightHero(there.page, there.d, view, pressed)} from={there && there.page} page={there?.page} newest={newest} head={last?.head ?? flightHead(view, id)} wire="fl" headId="flight" own down={down} lost={lost} flightPage={flightPage} moments={moments}>
            {!told && !failed && <div data-v="fl.state"><Sentence tone="working" icon="logbook" work={!lost}>{readingWords('logbook')}</Sentence></div>}
            {none && <div data-v="fl.state"><Sentence>{none}</Sentence></div>}
            {failed && (
              <div className="wl-page-logbook__group" data-v="fl.state">
                <Sentence tone="failed" icon="failed" second={failed}>{words.unread}</Sentence>
                <div><Button kind={there ? 'quiet' : 'filled'} press="fl.again" disabled={lost} onPress={again}>{words.again}</Button></div>
              </div>
            )}
            {there && <div className="wl-page-insights__presses"><Button kind="quiet" press="fl.open" onPress={() => open(id)}>{words.open}</Button></div>}
            {fix.end && <div data-v="fl.end"><EndSaid {...fix.end} /></div>}
          </Hero></Safe>
          {there && (
            <>
              {(['told', 'score', 'runway'] as const).map((part) => <Part {...there} view={view} id={part} key={part} />)}
              <Safe part="flight.beside" on={there.page}><Beside page={there.page} newest={newest} flightPage={flightPage} down={down} lost={lost} /></Safe>
              {(['gaps', 'real'] as const).map((part) => <Part {...there} view={view} id={part} key={part} />)}
            </>
          )}
        </div>
      </div>
      {there && <div data-v="fl.how"><Measured {...howFlight(there.page, view)} /></div>}
      {fix.ask}
    </>
  );
}
