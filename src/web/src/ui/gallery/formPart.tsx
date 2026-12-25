import { useMemo, useRef, useState } from 'react';
import { Button } from '../base/Button.tsx';
import { Sentence } from '../base/Sentence.tsx';
import { Tag } from '../base/Tag.tsx';
import { ChartKey, type Signs } from '../data/Chart.tsx';
import { FormTape, type FormTapeProps } from '../data/FormTape.tsx';
import { Progress } from '../data/Progress.tsx';
import { SelectBox } from '../form/SelectBox.tsx';
import { TextField } from '../form/TextField.tsx';
import { Popover } from '../overlay/Popover.tsx';
import { nothing } from './bookParts.tsx';

/** The form, the focus and what is next, from data that was worked out once. The tests of the scenes that draw them hold them to the page. */
export interface FormData {
  form: { title: string; signs: Signs; rows: (Omit<FormTapeProps, 'children'> & { id: string; before: string; value: string; after: string; tag?: string })[] };
  focus: { title: string; change?: string; goals: { id: string; name: string; count?: string; notes: string[] }[] };
  next: { title: string; rows: { id: string; name: string; left: string; share: number }[] };
}
type Named = { id: string; text: string };
export interface SheetData {
  words: { title: string; close: string; first: string; second: string; firstExplain: string; secondExplain: string; choose: string; noSecond: string; from: string; to: string; save: string; pick: string; cancel: string; reading: string; none: string };
  first: Named; second: Named; firsts: Named[]; seconds: Named[];
  band?: { from: string; to: string; say: string; fault: { at: string; text: string } | null };
  said?: { why: string; now?: string };
}

export const FormPart = ({ title, signs, rows }: FormData['form']) => (
  <div className="wl-page-logbook__narrow">
    <section className="wl-page-insights__section" aria-labelledby="form">
      <h2 className="wl-page-logbook__title" id="form">{title}</h2>
      <ChartKey signs={signs} />
      <ul className="wl-page-insights-form__rows" data-v="ins.form">{rows.map(({ id, before, value, after, tag, ...tape }) => <li key={id}><FormTape {...tape}>{before}{value && <> <b>{value}</b></>}{after}{tag && <> <Tag>{tag}</Tag></>}</FormTape></li>)}</ul>
    </section>
  </div>
);

function Sheet({ words, first, second, firsts, seconds, band, said, head, onClose }: SheetData & { head: React.RefObject<HTMLDivElement | null>; onClose: () => void }) {
  const anchor = useMemo(() => ({ get current() { return head.current?.querySelector('button') ?? null; } }), [head]), list = { close: words.close, reading: words.reading, none: words.none, most: '', count: String };
  const field = (at: 'from' | 'to') => <TextField label={words[at]} kind="number" most={4} value={band![at]} press={`ins.goals.${at}`} error={band!.fault?.at === at ? band!.fault.text : undefined} />;
  return (
    <Popover anchor={anchor} open onClose={onClose} title={words.title} heading close={words.close}>
      <div className="wl-page-insights-form__sheet" data-v="ins.focus.form">
        <SelectBox label={words.first} explain={words.firstExplain} placeholder={words.choose} value={first} options={firsts} words={list} press="ins.goals.first" onPick={nothing} />
        <SelectBox label={words.second} explain={words.secondExplain} placeholder={words.noSecond} value={second} options={seconds} words={list} press="ins.goals.second" onPick={nothing} />
        {band && <div className="wl-page-insights-form__band">{field('from')}{field('to')}<p className="wl-page-insights-form__bands">{band.say}</p></div>}
        {said && <Sentence tone="failed" icon="failed" second={said.now}>{said.why}</Sentence>}
        <div className="wl-page-insights-form__presses">
          <Button press="ins.goals.save" onPress={nothing}>{words.save}</Button>
          <Button kind="quiet" press="ins.goals.save" onPress={nothing}>{words.pick}</Button>
          <Button kind="link" press="ins.goals.cancel" onPress={onClose}>{words.cancel}</Button>
        </div>
      </div>
    </Popover>
  );
}

export function FocusPart({ title, change, goals, sheet }: FormData['focus'] & { sheet?: SheetData }) {
  const [open, setOpen] = useState(false), head = useRef<HTMLDivElement>(null);
  return (
    <div className="wl-page-logbook__narrow">
      <section className="wl-page-insights__section" aria-labelledby="focus">
        <div className="wl-page-insights__head" ref={head}>
          <h2 className="wl-page-logbook__title" id="focus">{title}</h2>
          {change && <Button kind="link" press="ins.focus.change" onPress={() => setOpen(true)}>{change}</Button>}
        </div>
        <div className="wl-page-insights-form__goals" data-v="ins.focus">
          {goals.map(({ id, name, count, notes }) => (
            <div key={id}>
              <p className="wl-page-insights-form__goal">{name}</p>
              {count && <p className="wl-page-logbook__quiet">{count}</p>}
              {notes.map((text) => <p className="wl-page-insights-form__note" key={text}>{text}</p>)}
            </div>
          ))}
        </div>
        {open && sheet && <Sheet {...sheet} head={head} onClose={() => setOpen(false)} />}
      </section>
    </div>
  );
}

export const NextPart = ({ title, rows }: FormData['next']) => (
  <div className="wl-page-logbook__wide">
    <section className="wl-page-insights__section" aria-labelledby="next">
      <h2 className="wl-page-logbook__title" id="next">{title}</h2>
      <ul className="wl-page-insights-form__rows" data-v="ins.next">{rows.map(({ id, ...row }) => <li key={id}><Progress {...row} /></li>)}</ul>
    </section>
  </div>
);
