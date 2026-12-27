import { useState } from 'react';
import { Button } from '../base/Button.tsx';
import { Icon } from '../base/Icon.tsx';
import { Sentence } from '../base/Sentence.tsx';
import { GateDots, type GateDotsProps } from '../data/GateDots.tsx';
import { TrendLine, type TrendLineProps, type TrendPoint } from '../data/TrendLine.tsx';
import { SelectBox } from '../form/SelectBox.tsx';
import { nothing, Numbers, type Way } from './bookParts.tsx';

/** "For the next flight" and the page of the goals, from data that was worked out once. The tests of the scenes that draw them hold them to the page. */
type Drawing =
  | { kind: 'dots'; label: string; points: TrendPoint[]; chart: Pick<TrendLineProps, 'form' | 'band' | 'scale' | 'side' | 'lines' | 'head' | 'signs'> }
  | ({ kind: 'gates'; label: string } & Pick<GateDotsProps, 'flights' | 'rows' | 'head' | 'words' | 'newest'>)
  | { kind: 'alone'; id: string; said: string };
export interface FocusData {
  words: { title: string; change: string; make: string; open: string };
  said: string[]; change: boolean;
  goals: { id: string; name: string; lines: string[]; ways: Way[][]; quiet: string | null; make: object | null; ask: string | null; drawing: Drawing | null }[];
}
type Named = { id: string; text: string };
export interface GoalData {
  words: { page: string; back: string; close: string; goals: string; second: string; secondExplain: string; choose: string; noSecond: string; band: string; bandExplain: string; save: string; pick: string; cancel: string; reading: string; none: string };
  lead: string; rows: { id: string; name: string; aim: string; missed: string; quiet?: string }[]; first: string;
  second?: Named; seconds?: Named[]; band?: Named; bands?: Named[];
  said?: { why: string; now?: string };
}

function Points({ drawing, open: text }: { drawing: Drawing; open: string }) {
  const last = drawing.kind === 'dots' ? drawing.points.at(-1)! : drawing.kind === 'gates' ? drawing.flights.at(-1)! : drawing, [value, setValue] = useState(last.id), by = { value, press: 'ins.focus.pick', onPick: setValue, onOpen: nothing, open: { text, press: 'ins.focus.open' } };
  if (drawing.kind === 'alone') return <p>{drawing.said} <Button kind="link" beside press="ins.focus.open" onPress={nothing}>{text}</Button></p>;
  if (drawing.kind === 'dots') return <TrendLine {...drawing.chart} {...by} label={() => drawing.label} points={drawing.points} />;
  const { label, flights, rows, head, words, newest } = drawing;
  return <GateDots whole label={() => label} empty="" flights={flights} rows={rows} head={head} words={words} newest={newest} pick={by} />;
}

export function FocusPart({ words, said, change, goals }: FocusData) {
  const changes = change && <Button kind="quiet" press="ins.focus.change" onPress={nothing}>{words.change}</Button>;
  return (
    <div className="wl-page-logbook__all">
      <section className="wl-page-insights-focus" aria-labelledby="focus">
        <h2 className="wl-page-insights-focus__title" id="focus">{words.title}</h2>
        {said.length > 0 && <div data-v="ins.focus">{said.map((text) => <p className="wl-page-insights-focus__lead" key={text}>{text}</p>)}</div>}
        {goals.map((goal, i) => (
          <div className="wl-page-insights-focus__goal" key={goal.id}>
            <div data-v="ins.focus">
              <h3 className="wl-page-insights-focus__name">{goal.name}</h3>
              {goal.lines.map((text, n) => <p className="wl-page-insights-focus__lead" key={text}><Numbers text={text} ways={goal.ways[n]} /></p>)}
              {goal.quiet && <p className="wl-page-insights-focus__quiet">{goal.quiet}</p>}
              <div className="wl-page-insights-focus__presses">
                {goal.make && <Button kind="quiet" press="ins.goals.save" onPress={nothing}>{words.make}</Button>}
                {i === 0 && changes}
                {goal.ask && <div className="wl-page-insights-focus__ask"><Button kind="link" press="ins.focus.question" onPress={nothing}>{goal.ask}</Button></div>}
              </div>
            </div>
            {goal.drawing && <div className="wl-page-insights-focus__points" data-v="ins.focus.points"><Points drawing={goal.drawing} open={words.open} /></div>}
          </div>
        ))}
        {goals.length === 0 && change && <div>{changes}</div>}
      </section>
    </div>
  );
}

export function GoalPart({ words, lead, rows, first, second, seconds, band, bands, said }: GoalData) {
  const list = { close: words.close, reading: words.reading, none: words.none, most: '', count: String };
  return (
    <>
      <section className="wl-page-insights-focus__page" aria-labelledby="goal">
        <div><Button kind="link" icon="chevron-left" press="ins.goals.back" onPress={nothing}>{words.back}</Button></div>
        <h2 className="wl-page-insights-focus__top" id="goal" tabIndex={-1}>{words.page}</h2>
        <p className="wl-page-insights-focus__lead">{lead}</p>
      </section>
      <div className="wl-page-insights-focus__form" data-v="ins.focus.form">
        <div className="wl-page-insights-focus__rows" role="radiogroup" aria-label={words.goals}>
          {rows.map((r) => (
            <button type="button" className="wl-page-insights-focus__row" role="radio" key={r.id} value={r.id} aria-checked={r.id === first} tabIndex={r.id === first ? 0 : -1} data-press="ins.goals.first" onClick={nothing}>
              <span className="wl-page-insights-focus__sign">{r.id === first && <Icon name="check" size={18} />}</span>
              <span><b>{r.name}</b><span className="wl-page-insights-focus__aim">{r.aim}</span></span>
              <span className="wl-page-insights-focus__missed">{r.missed}{r.quiet && <span className="wl-page-insights-focus__aim">{r.quiet}</span>}</span>
            </button>
          ))}
        </div>
        {second && <SelectBox label={words.second} explain={words.secondExplain} placeholder={words.noSecond} value={second} options={seconds!} words={list} press="ins.goals.second" onPick={nothing} />}
        {band && <SelectBox label={words.band} explain={words.bandExplain} placeholder={words.choose} value={band} options={bands!} words={list} press="ins.goals.band" onPick={nothing} />}
        {said && <Sentence tone="failed" icon="failed" second={said.now}>{said.why}</Sentence>}
        <div className="wl-page-insights-focus__presses">
          <Button press="ins.goals.save" onPress={nothing}>{words.save}</Button>
          <Button kind="quiet" press="ins.goals.save" onPress={nothing}>{words.pick}</Button>
          <Button kind="link" press="ins.goals.cancel" onPress={nothing}>{words.cancel}</Button>
        </div>
      </div>
    </>
  );
}
