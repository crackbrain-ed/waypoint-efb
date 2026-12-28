// The page of one flight: its top as on Insights, then what was told and met, the landing in parts and on the runway, its pauses, and the real flight.
import { useCallback, type ReactNode } from 'react';
import { readingWords } from '../../reading.ts';
import { backTo, flightHead, flightHero, gapsOf, howFlight, realOf, runwayOf, runwayWords, scoreOf, toldRows, words, type Line } from '../../stage/insights/flight.ts';
import type { Debrief, FlightPage, Insights } from '../../state.ts';
import { Button } from '../../ui/base/Button.tsx';
import { Icon } from '../../ui/base/Icon.tsx';
import { Sentence } from '../../ui/base/Sentence.tsx';
import { RunwayView } from '../../ui/data/RunwayView.tsx';
import { ScoreBar } from '../../ui/data/ScoreBar.tsx';
import { Beside } from './Beside.tsx';
import { Hero } from './Hero.tsx';
import { Measured } from './Measured.tsx';
import type { TabProps } from './tab.ts';
import { useKept, useReading } from './useKept.ts';
import { useRead } from './useRead.ts';

interface Told { page: FlightPage; d: Debrief | null }

const Lines = ({ lines }: { lines: readonly Line[] }) => (
  <dl>{lines.map((l) => <div className="wl-page-insights-flight__line" key={l.id}><dt className="wl-page-insights-flight__told">{l.name}</dt><dd className="wl-page-insights-flight__text" data-quiet={l.quiet}>{l.text}</dd>{l.note && <dd className="wl-page-insights-flight__note">{l.note}</dd>}</div>)}</dl>
);
/** One of two that stand beside each other. */
const Half = ({ id, title, wire, children }: { id: string; title: string; wire: string; children: ReactNode }) => (
  <section className="wl-page-insights-flight__half" aria-labelledby={id} data-v={wire}><h2 className="wl-page-logbook__title" id={id}>{title}</h2>{children}</section>
);

function Below({ page, d, view, children }: Told & { view: Insights; children: ReactNode }) {
  const score = scoreOf(page, d), [part, setPart] = useKept<string | null>('part', score.open), runway = runwayOf(page, view), gaps = gapsOf(page), real = realOf(page);
  return (
    <>
      <Half id="flight-told" title={words.told} wire="fl.told"><Lines lines={toldRows(page)} /></Half>
      <Half id="flight-score" title={score.title} wire="fl.score">
        <div>
          <ScoreBar number={score.none ? undefined : 'above'} none={score.none ?? ''} label={words.parts} parts={score.parts} head={words.partsHead} pick={{ value: part, press: 'fl.score.part', onPick: setPart }} />
          <Lines lines={[score.flight]} />
        </div>
      </Half>
      <section className="wl-page-logbook__all wl-page-insights__section" aria-labelledby="flight-runway" data-v="fl.runway">
        <h2 className="wl-page-logbook__title" id="flight-runway">{words.runway}</h2>
        <RunwayView {...runwayWords} label={runway.label} landings={runway.landings} empty={runway.empty} />
        {runway.say && <p>{runway.say}</p>}
        {runway.wind && <p className="wl-page-logbook__quiet">{runway.wind}</p>}
      </section>
      {children}
      <Half id="flight-gaps" title={words.gaps} wire="fl.gaps">
        {gaps.say ? <p>{gaps.say}</p> : <Lines lines={gaps.rows} />}
        {gaps.older && <p className="wl-page-insights-flight__note">{gaps.older}</p>}
      </Half>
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
    </>
  );
}

export default function Flight({ view, sub, from, up, open, beside, down, lost, flightPage, moments, debrief }: TabProps) {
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
  return (
    <>
      <div className="wl-page-insights-flight">
        <div className="wl-page-insights-flight__way">
          <Button kind="link" icon="chevron-left" press="fl.back" onPress={up}>{backTo(from, view.logbook)}</Button>
          {there?.page.before && <Button kind="link" icon="chevron-left" press="fl.before" onPress={() => turn(there.page.before!)}>{words.before}</Button>}
          {there?.page.after && <Button kind="link" press="fl.after" onPress={() => turn(there.page.after!)}>{words.after}<Icon name="chevron-right" size={18} /></Button>}
        </div>
        <div className="wl-page-logbook">
          <Hero id={id} of={(pressed) => there && flightHero(there.page, there.d, view, pressed)} from={there && there.page} page={there?.page} newest={newest} head={last?.head ?? flightHead(view, id)} wire="fl" headId="flight" own down={down} lost={lost} flightPage={flightPage} moments={moments}>
            {!told && !failed && <div data-v="fl.state"><Sentence tone="working" icon="logbook" work={!lost}>{readingWords('logbook')}</Sentence></div>}
            {none && <div data-v="fl.state"><Sentence>{none}</Sentence></div>}
            {failed && (
              <div className="wl-page-logbook__group" data-v="fl.state">
                <Sentence tone="failed" icon="failed" second={failed}>{words.unread}</Sentence>
                <div><Button kind={there ? 'quiet' : 'filled'} press="fl.again" disabled={lost} onPress={again}>{words.again}</Button></div>
              </div>
            )}
            {there && <div className="wl-page-insights__presses"><Button kind="quiet" press="fl.open" onPress={() => open(id)}>{words.open}</Button></div>}
          </Hero>
          {there && <Below {...there} view={view}><Beside page={there.page} newest={newest} flightPage={flightPage} down={down} lost={lost} /></Below>}
        </div>
      </div>
      {there && <div data-v="fl.how"><Measured {...howFlight(there.page, view)} /></div>}
    </>
  );
}
