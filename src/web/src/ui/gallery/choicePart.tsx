import { Button } from '../base/Button.tsx';
import { GroupRows, type GroupRow } from '../data/GroupRows.tsx';
import { Choice, type ChoiceProps } from '../form/Choice.tsx';
import { LineOrBox, SelectBox, type SelectOption } from '../form/SelectBox.tsx';
import { nothing, Numbers, type Way } from './bookParts.tsx';

/** What is chosen over an answer and its flights in groups, from data that was worked out once. pages/logbook/answerScene.test.ts holds them to the page. */
export type ListWords = Record<'close' | 'reading' | 'none' | 'most', string>;
export interface Pick { label: string; value: string | null; options: SelectOption[] }
export interface ChoicesData { type: Pick | null; range: Pick | null; of: string }
export interface SplitData { title: string; by: Pick; what: string; rows: (Omit<GroupRow, 'count'> & { count: { text: string; ways?: Way[] } })[]; signs: { each: string; middle: string | null } | null; more: string | null; notes: string[] }

export const PickBox = ({ label, value, options, list, press }: Pick & { list: ListWords; press: string }) => (
  <div className="wl-page-insights-answer__type"><SelectBox label={label} placeholder="" value={options.find((o) => o.id === value)} options={options} words={{ ...list, count: String }} press={press} onPick={nothing} /></div>
);
export const ChoicesPart = ({ type, range, of, list }: ChoicesData & { list: ListWords }) => (
  <div className="wl-page-insights-answer__choices">
    {(type || range) && (
      <div className="wl-page-insights-answer__picks">
        {type && <PickBox {...type} list={list} press="ins.answer.type" />}
        {range && <Choice options={range.options as unknown as ChoiceProps['options']} value={range.value} label={range.label} press="ins.answer.range" onPick={nothing} />}
      </div>
    )}
    <p className="wl-page-insights__sub" data-v="ins.answer.of" aria-live="polite">{of}</p>
  </div>
);
export const SplitPart = ({ title, by, what, rows, signs, more, notes, list }: SplitData & { list: ListWords }) => (
  <section className="wl-page-insights__section" aria-labelledby="split">
    <h2 className="wl-page-logbook__title" id="split">{title}</h2>
    <LineOrBox label={by.label} placeholder="" value={by.options.find((o) => o.id === by.value)} options={by.options} words={{ ...list, count: String }} press="ins.answer.split" onPick={nothing} />
    <div className="wl-page-insights-answer__groups" data-v="ins.answer.groups"><p className="wl-page-insights__sub" aria-live="polite">{what}</p><GroupRows rows={rows.map(({ count, ...row }) => ({ ...row, count: <Numbers text={count.text} ways={count.ways} /> }))} signs={signs ?? undefined} /></div>
    {more && <div><Button kind="quiet" press="ins.answer.airframes" onPress={nothing}>{more}</Button></div>}
    {notes.map((n) => <p className="wl-page-insights__sub" key={n}>{n}</p>)}
  </section>
);
