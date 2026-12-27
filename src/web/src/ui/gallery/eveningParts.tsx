import { AtcLanes, type AtcLanesProps } from '../data/AtcLanes.tsx';
import { EveningSteps, type EveningStepsProps } from '../data/EveningSteps.tsx';
import { FigureTable, type FigureTableProps } from '../data/FigureTable.tsx';
import { TrendLine, type TrendLineProps } from '../data/TrendLine.tsx';
import { nothing } from './bookParts.tsx';

/** The steps of an evening and the evenings before it, on their tab and on the page of their question, and what the page of ATC has. */
export interface StepsData { rows: EveningStepsProps['rows']; note: string | null }
export type DotsData = Pick<TrendLineProps, 'points' | 'side' | 'scale'> & { label: string };
export interface EveningWords { open: string; steps: Pick<EveningStepsProps, 'label' | 'sign'>; dots: Pick<TrendLineProps, 'form' | 'lines' | 'head' | 'usual' | 'none' | 'signs'> }
export interface AtcWords { lanes: Pick<AtcLanesProps, 'signs' | 'ends' | 'head' | 'empty'>; positions: Pick<FigureTableProps, 'label' | 'head' | 'least'> }
export interface AtcData { title: string; label: string; lanes: AtcLanesProps['lanes']; last: { title: string; rows: FigureTableProps['rows']; none: string | null } }

export const StepsPart = ({ rows, note, words }: StepsData & { words: EveningWords }) => (
  <div data-v="ev.steps"><EveningSteps {...words.steps} rows={rows} />{note && <p className="wl-page-insights__sub">{note}</p>}</div>
);
export const DotsPart = ({ points, side, scale, label, words }: DotsData & { words: EveningWords }) => (
  <div data-v="ev.bars"><TrendLine {...words.dots} label={() => label} points={points} side={side} scale={scale} value={points.at(-1)!.id} press="ev.dots.pick" onPick={nothing} onOpen={nothing} open={{ text: words.open, press: 'ev.dots.open' }} /></div>
);
export const AtcPart = ({ title, label, lanes, last, words }: AtcData & { words: AtcWords }) => (
  <>
    <section className="wl-page-insights__section" aria-labelledby="atc">
      <h2 className="wl-page-logbook__title" id="atc">{title}</h2>
      <div data-v="ins.atc.flights"><AtcLanes {...words.lanes} label={label} lanes={lanes} /></div>
    </section>
    <section className="wl-page-insights__section" aria-labelledby="atc-last">
      <h2 className="wl-page-logbook__title" id="atc-last">{last.title}</h2>
      <div data-v="ins.atc.positions">{last.none ? <p>{last.none}</p> : <FigureTable {...words.positions} rows={last.rows} />}</div>
    </section>
  </>
);
