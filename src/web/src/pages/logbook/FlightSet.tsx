// The flights behind a number, one step down from the page it stands on: how many, what they have in common, their middles beside the others, a
// drawing to pick one from, and the list. A choice changes the set in its place, so the way back goes on leading to the page of the number.
import { useCallback, useEffect, useMemo, useRef, type ReactNode } from 'react';
import { readingWords } from '../../reading.ts';
import { questionOf } from '../../stage/insights/answers.ts';
import { backTo } from '../../stage/insights/flight.ts';
import { conditionsOf, FIRST_MEASURE, hasPickers, headOf, leftSay, list, measureOf, measureOptions, middlesOf, pointsOf, pressedSay, setOf, withOne, words, type SetKey } from '../../stage/insights/set.ts';
import type { FlightSetView, Insights, LogRow } from '../../state.ts';
import { Button } from '../../ui/base/Button.tsx';
import { Sentence } from '../../ui/base/Sentence.tsx';
import { Value } from '../../ui/base/Value.tsx';
import { TrendLine } from '../../ui/data/TrendLine.tsx';
import { LineOrBox } from '../../ui/form/SelectBox.tsx';
import { Safe } from '../Safe.tsx';
import { Listed } from './Listed.tsx';
import { SetPickers } from './SetPickers.tsx';
import type { TabProps } from './tab.ts';
import { useKept, useReading } from './useKept.ts';
import { useRead } from './useRead.ts';

/** `answer` null: the core knows no such set. */
interface Read { of: string; answer: FlightSetView | null }

function Drawn({ rows, view, measure, onMeasure, onOpen }: { rows: readonly LogRow[]; view: Insights; measure: string; onMeasure: (id: string) => void; onOpen: (flight: string) => void }) {
  const [picked, pick] = useKept('fs.flight', ''), id = measureOf(view, measure), drawn = pointsOf(rows, id, view), options = measureOptions(view), chart = typeof drawn === 'string' ? null : drawn;
  return (
    <section className="wl-page-insights__section" aria-label={words.show}>
      <LineOrBox label={words.show} placeholder="" value={options.find((o) => o.id === id)} options={options} words={list} press="fs.measure" onPick={onMeasure} />
      <div data-v="fs.points">
        {chart ? <TrendLine {...chart.chart} label={() => chart.label} value={picked} press="fs.point" onPick={pick} onOpen={onOpen} open={{ text: words.open, press: 'fs.landing' }} /> : <p className="wl-page-insights__empty">{drawn as string}</p>}
        {chart?.note && <p className="wl-page-insights__sub">{chart.note}</p>}
      </div>
    </section>
  );
}

export default function FlightSet({ view, sub, lost, asked, up, from, down, beside, onSub, again, flightSet }: TabProps) {
  const set = sub.set!, seen = useRef<Read | null>(null), half = useRef(false), [measure, setMeasure] = useKept<string>('fs.measure', FIRST_MEASURE);
  const read = useCallback((): Promise<Read> => flightSet(set).then((answer) => ({ of: set, answer }), (e: Error & { status?: number }) => {
    if (e.status === 400) return { of: set, answer: null };
    throw e;
  }), [flightSet, set]);
  const { told, failed, again: retry } = useRead(read, `${view.logbook[0]?.id} ${view.logbook.length} ${view.waiting} ${half.current ? view.now : ''}`);
  // Until the next set is there the one before it stays, whole: its number, its words and its flights belong together.
  const shown = failed && told?.of !== set ? null : told, answer = shown?.answer ?? null, waits = !failed && told?.of !== set, unread = answer !== null && answer.count === null;
  const book = useMemo(() => new Map(view.logbook.map((r) => [r.id, r])), [view.logbook]), rows = useMemo(() => answer?.ids.flatMap((id) => book.get(id) ?? []) ?? [], [answer, book]), pressed = asked?.set === set ? asked.n : null;
  const conditions = conditionsOf(set), said = shown ? conditionsOf(shown.of) : conditions, head = headOf(answer ? answer.count : pressed, said ?? {}, view);
  useReading((!told && !failed) || unread);
  // A choice begins the page anew, but for the value that is drawn.
  useEffect(() => setMeasure(measure), [set]);
  // The number that was pressed is of an older book, or flights are named that the page has not read yet: both are read once more.
  useEffect(() => {
    if (!told?.answer || told.of !== set || seen.current === told) return;
    seen.current = told;
    const { count, ids } = told.answer;
    // Not all flights were read when it was counted: it is asked again with the next read of them.
    half.current = count === null;
    if (count === null || (pressed !== null && count !== pressed) || ids.some((id) => !book.has(id))) again();
  }, [told]);
  const change = (key: SetKey, value: string | null) => { const next = setOf(withOne(conditions ?? {}, key, value)); if (next) beside({ tab: 'logbook', set: next }); else onSub({ tab: 'logbook' }); };
  const open = (flight: string) => down({ tab: 'logbook', flight }), all = <div><Button kind="quiet" press="fs.all" onPress={() => onSub({ tab: 'logbook' })}>{words.all}</Button></div>;
  const frame = (title: string, lead: string | null, more: ReactNode) => (
    <>
      <section className="wl-page-insights__section" aria-labelledby="set">
        <div><Button kind="link" icon="chevron-left" press="fs.back" onPress={up}>{from.q ? questionOf(from.q) : backTo(from)}</Button></div>
        <div data-v="fs.head" aria-live="polite"><h2 className="wl-page-insights__answer" id="set" tabIndex={-1}>{title}</h2>{lead && <p className="wl-page-insights-set__lead">{lead}</p>}</div>
      </section>
      {more}
    </>
  );
  if (!conditions || (shown && !shown.answer)) return frame(words.cant, words.cantWhy, all);
  const middles = answer && middlesOf(answer, rows, said ?? {}, view), changed = answer?.count != null && pressed !== null ? pressedSay(pressed, answer.count) : null;
  return frame(head.title, head.lead, (
    <>
      <div className="wl-page-insights__section" aria-busy={waits || undefined}>
        {changed && <p data-v="fs.head">{changed}</p>}
        <SetPickers conditions={conditions} view={view} onPick={change} />
        {head.loose.length > 0 && <ul className="wl-page-insights-set__loose">{head.loose.map(({ key, text, name }) => <li className="wl-page-insights-set__off" key={key}><Button kind="link" icon="x" start press="fs.off" name={name} onPress={() => change(key, null)}>{text}</Button></li>)}</ul>}
        {failed && <Sentence tone="failed" icon="failed" second={failed}>{words.unread}</Sentence>}
        {failed && <div><Button kind={answer ? 'quiet' : 'filled'} press="fs.again" disabled={lost} onPress={retry}>{words.again}</Button></div>}
        {((!answer && !failed) || unread) && <Sentence tone="working" icon="logbook" work={!lost}>{readingWords('logbook')}</Sentence>}
        {middles && (
          <div className="wl-page-insights-set__middles" data-v="fs.middles">
            {'says' in middles ? <p className="wl-page-logbook__quiet">{middles.says}</p> : (
              <>
                <ul className="wl-page-insights__figures">{middles.facts.map(({ id, sign, under, ...f }) => <li key={id}><Value wire="fs.middles" {...f} state={sign ? 'sign' : 'ok'} sign={sign} under={under ? { text: under, whole: true } : undefined} /></li>)}</ul>
                {middles.notes.map((n) => <p className="wl-page-insights__sub" key={n}>{n}</p>)}
              </>
            )}
          </div>
        )}
        {answer && leftSay(answer).map((n) => <p className="wl-page-insights__sub" data-v="fs.left" key={n}>{n}</p>)}
      </div>
      {(answer?.count === 0 || !hasPickers(view)) && all}
      {rows.length > 1 && <Safe part="set.drawing" on={rows}><Drawn rows={rows} view={view} measure={measure} onMeasure={setMeasure} onOpen={open} /></Safe>}
      {rows.length > 0 && <Safe part="set.list" on={rows} key={shown!.of}><Listed view={view} flights={rows} title={rows.length > 1 ? words.title : words.one} down={down} /></Safe>}
    </>
  ));
}
