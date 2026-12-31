import { useLayoutEffect, useState, type ReactNode } from 'react';
import book from '../../../../../../design-system/line/scenes/logbook.json';
import data from '../../../../../../design-system/line/scenes/insights-flight.json';
import { Button } from '../../base/Button.tsx';
import { Icon } from '../../base/Icon.tsx';
import { Sentence } from '../../base/Sentence.tsx';
import { RunwayView, type RunwayViewProps } from '../../data/RunwayView.tsx';
import { ScoreBar, type ScoreBarProps } from '../../data/ScoreBar.tsx';
import { TwoHeights, type TwoHeightsProps } from '../../data/TwoHeights.tsx';
import { SelectBox, type SelectOption } from '../../form/SelectBox.tsx';
import { EndSaid, type EndLines } from '../../lib/endSaid.tsx';
import { apart } from '../apart.ts';
import { HeroPart, type HeroData } from '../heroPart.tsx';
import { BookPage, checkBook, type BookFrame } from '../bookPage.tsx';
import { How, nothing, type HowFacts, type HowWords } from '../bookParts.tsx';

/** The page of one flight, from data that was worked out once. pages/logbook/flightScene.test.ts holds the data to the page. */
interface Line { id: string; name: string; text: string; quiet?: boolean; note?: string }
interface Cell { text: string; missing: boolean }
interface BesideDrawn { names: string[]; heights: TwoHeightsProps; notes: string[]; rows: { id: string; name: string; own: Cell; other: Cell; notes: string[] }[] }
interface Drawn {
  atBeside?: true; lower?: true; choices?: SelectOption[]; chosen?: string; beside?: 'reading' | { unread: string } | BesideDrawn;
  back: string; head: string; reading?: string; none?: string; unread?: string; before?: boolean; after?: boolean;
  last?: HeroData; end?: EndLines;
  told?: Line[]; score?: { title: string; none: string | null; parts: ScoreBarProps['parts']; open: string | null; flight: Line };
  runway?: Pick<RunwayViewProps, 'label' | 'landings' | 'empty'> & { say: string | null; wind: string };
  gaps?: { rows: Line[]; say: string | null; older: string | null }; how?: HowFacts & { link: string };
  real?: { who: string | null; rows: { id: string; name: string; yours: string; real: string; missing: boolean }[]; sentences: string[]; none: string | null };
}
type Words = Record<'unread' | 'again' | 'open' | 'before' | 'after' | 'told' | 'runway' | 'gaps' | 'real' | 'parts', string> & { table: string[]; partsHead: [string, string, string] };
const { frame, measured } = book as unknown as { frame: BookFrame; measured: HowWords };
type BesideWords = Record<'title' | 'label' | 'explain' | 'close' | 'reading' | 'unread' | 'again' | 'open' | 'value', string>;
const { words, besideWords, runwayWords, drawn } = data as unknown as { words: Words; besideWords: BesideWords; runwayWords: Pick<RunwayViewProps, 'signs' | 'head' | 'words'>; drawn: Record<string, Drawn> };

const PROFILE = '[data-v="fl.profile"]';
/** From further down: the name of the view, whose it is, and the heading it begins at, or the evening. */
const LOWER: Record<string, [view: string, at: string | null]> = { below: ['last', 'flight-told'], foot: ['last', null], 'older below': ['older', 'flight-told'], ...Object.fromEntries(Object.keys(drawn).filter((view) => drawn[view].lower).map((view) => [`${view} below`, [view, PROFILE]])) };
export const views = [...Object.keys(drawn), ...Object.keys(LOWER)];
const lowerOf = (view: string) => LOWER[view] ?? (drawn[view].atBeside ? [view, 'beside'] as const : undefined);
/** Only the ring and the wind along the way move, and they keep their still pictures themselves. */
export const stillElsewhere = true;
/** Every view is measured at every size. The pictures of the main one are kept at all, of the others wide and on a phone. */
export const kept = Object.fromEntries(views.filter((v) => v !== 'last').map((v) => [v, [[1280, 800], [390, 844]] as [number, number][]]));

const Lines = ({ lines }: { lines: readonly Line[] }) => (
  <dl>{lines.map((l) => <div className="wl-page-insights-flight__line" key={l.id}><dt className="wl-page-insights-flight__told">{l.name}</dt><dd className="wl-page-insights-flight__text" data-quiet={l.quiet}>{l.text}</dd>{l.note && <dd className="wl-page-insights-flight__note">{l.note}</dd>}</div>)}</dl>
);
const Half = ({ id, title, wire, children }: { id: string; title: string; wire: string; children: ReactNode }) => (
  <section className="wl-page-insights-flight__half" aria-labelledby={id} data-v={wire}><h2 className="wl-page-logbook__title" id={id}>{title}</h2>{children}</section>
);

function Beside({ choices = [], chosen: first, beside }: Pick<Drawn, 'choices' | 'chosen' | 'beside'>) {
  const [id, setId] = useState(first), chosen = choices.find((c) => c.id === id);
  if (!choices.length) return null;
  return (
    <section className="wl-page-logbook__all wl-page-insights__section" aria-labelledby="flight-beside" id="beside" data-v="fl.beside">
      <div className="wl-page-insights-flight__beside">
        <h2 className="wl-page-logbook__title" id="flight-beside">{besideWords.title}</h2>
        <SelectBox label={besideWords.label} explain={besideWords.explain} placeholder="" value={chosen && { id: chosen.id, text: chosen.text }} options={choices} words={{ close: besideWords.close, reading: besideWords.reading, none: '', most: '', count: String }} press="fl.beside.pick" onPick={setId} />
      </div>
      {beside === 'reading' && <Sentence tone="working" icon="logbook">{besideWords.reading}</Sentence>}
      {typeof beside === 'object' && 'unread' in beside && <div className="wl-page-logbook__group"><Sentence tone="failed" icon="failed" second={beside.unread}>{besideWords.unread}</Sentence><div><Button kind="quiet" press="fl.beside.again" onPress={nothing}>{besideWords.again}</Button></div></div>}
      {typeof beside === 'object' && 'rows' in beside && (
        <>
          <TwoHeights {...beside.heights} />
          {beside.notes.map((text) => <p className="wl-page-logbook__quiet" key={text}>{text}</p>)}
          <table className="wl-page-insights-flight__table wl-page-insights-flight__table--beside" aria-labelledby="flight-beside">
            <thead><tr><th className="wl-page-insights-flight__over" scope="col"><span className="wl-said">{besideWords.value}</span></th>{beside.names.map((name) => <th className="wl-page-insights-flight__over" scope="col" key={name}>{name}</th>)}</tr></thead>
            <tbody>{beside.rows.map((r) => (
              <tr key={r.id}>
                <th className="wl-page-insights-flight__name" scope="row">{r.name}{r.notes.map((note) => <span className="wl-page-insights-flight__note" key={note}> {note}</span>)}</th>
                <td className="wl-page-insights-flight__cell" data-quiet={r.own.missing || undefined}>{r.own.missing ? r.own.text : <b>{r.own.text}</b>}</td>
                <td className="wl-page-insights-flight__cell" data-quiet={r.other.missing || undefined}>{r.other.text}</td>
              </tr>
            ))}</tbody>
          </table>
        </>
      )}
      {beside && <div><Button kind="link" start press="fl.beside.open" onPress={nothing}>{besideWords.open}<Icon name="chevron-right" size={18} /></Button></div>}
    </section>
  );
}

function Below({ told, score, runway, gaps, real, ...others }: Required<Pick<Drawn, 'told' | 'score' | 'runway' | 'gaps' | 'real'>> & Pick<Drawn, 'choices' | 'chosen' | 'beside'>) {
  const [part, setPart] = useState(score.open);
  return (
    <>
      <Half id="flight-told" title={words.told} wire="fl.told"><Lines lines={told} /></Half>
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
      <Beside {...others} />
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

export default function Scene({ view = 'last' }: { view?: string }) {
  const { end, back, head, reading, none, unread, before, after, last, told, score, runway, gaps, real, how, choices, chosen, beside } = drawn[LOWER[view]?.[0] ?? view];
  useLayoutEffect(() => {
    const lower = lowerOf(view);
    if (!lower) return;
    // The pictures are taken in one page of many sizes, and a chart takes its height a moment later.
    const main = document.querySelector('main')!, down = () => { main.scrollTop = lower[1] ? main.scrollTop + document.querySelector(lower[1].startsWith('[') ? lower[1] : `#${lower[1]}`)!.getBoundingClientRect().top - main.getBoundingClientRect().top : main.scrollHeight; }, sizes = new ResizeObserver(down);
    down();
    for (const part of [main, ...main.children]) sizes.observe(part);
    return () => sizes.disconnect();
  }, [view]);
  return (
    <BookPage frame={frame} tab="logbook">
      <div className="wl-page-insights-flight">
        <div className="wl-page-insights-flight__way">
          <Button kind="link" icon="chevron-left" press="fl.back" onPress={nothing}>{back}</Button>
          {before && <Button kind="link" icon="chevron-left" press="fl.before" onPress={nothing}>{words.before}</Button>}
          {after && <Button kind="link" press="fl.after" onPress={nothing}>{words.after}<Icon name="chevron-right" size={18} /></Button>}
        </div>
        <div className="wl-page-logbook">
          <HeroPart head={head} last={last} wire="fl" headId="flight" own>
            {reading && <div data-v="fl.state"><Sentence tone="working" icon="logbook">{reading}</Sentence></div>}
            {none && <div data-v="fl.state"><Sentence>{none}</Sentence></div>}
            {unread && <div className="wl-page-logbook__group" data-v="fl.state"><Sentence tone="failed" icon="failed" second={unread}>{words.unread}</Sentence><div><Button press="fl.again" onPress={nothing}>{words.again}</Button></div></div>}
            {last && <div className="wl-page-insights__presses"><Button kind="quiet" press="fl.open" onPress={nothing}>{words.open}</Button></div>}
            {end && <div data-v="fl.end"><EndSaid lines={end} lost={false} open={false} onOpen={nothing} /></div>}
          </HeroPart>
          {told && score && runway && gaps && real && <Below told={told} score={score} runway={runway} gaps={gaps} real={real} choices={choices} chosen={chosen} beside={beside} key={view} />}
        </div>
      </div>
      {how && <div data-v="fl.how"><How title={how.title} measure={how.measure} said={{ ...measured, link: how.link }} /></div>}
    </BookPage>
  );
}

/** Besides what every tab is held to: no figure of a line runs into its name, and no word reaches out of its half. */
export function check(): string[] {
  const wrong = [...checkBook(), ...apart()];
  for (const half of document.querySelectorAll('.wl-page-insights-flight__half')) {
    const { right } = half.getBoundingClientRect(), over = [...half.querySelectorAll('*')].find((e) => !e.closest('.wl-said') && e.getBoundingClientRect().right > right + 1);
    if (over) wrong.push(`"${over.textContent!.slice(0, 40)}" reaches out of its half`);
  }
  return wrong;
}
