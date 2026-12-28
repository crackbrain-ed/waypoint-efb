import type { ReactNode } from 'react';
import { Button } from '../base/Button.tsx';
import { ChartKey, type Signs } from '../data/Chart.tsx';
import { FormTape, type FormTapeProps } from '../data/FormTape.tsx';
import { TwoCounts, type Count } from '../data/TwoCounts.tsx';
import { ChoicesPart, SplitPart, type ChoicesData, type ListWords, type SplitData } from './choicePart.tsx';
import { How, nothing, Numbers, type HowFacts, type HowWords, type Way } from './bookParts.tsx';

/** What several scenes of the questions' pages draw, from data that was worked out once: the frame, what goes with it, and the habit. */
export interface FrameData { question: string; title: string; ways?: Way[]; how: HowFacts; choices?: ChoicesData; split?: SplitData }
export interface FrameWords { back: string; how: string; list?: ListWords }
export const AnswerFrame = ({ question, title, ways, how, choices, split, words, measured, children }: FrameData & { words: FrameWords; measured: HowWords; children: ReactNode }) => (
  <>
    <section className="wl-page-insights__section" aria-labelledby="answer">
      <div><Button kind="link" icon="chevron-left" press="ins.answer.back" onPress={nothing}>{words.back}</Button></div>
      <div data-v="ins.answer">
        <p className="wl-page-logbook__quiet" id="answer-question">{question}</p>
        <h2 className="wl-page-insights__answer" id="answer" aria-describedby="answer-question" tabIndex={-1}><Numbers text={title} ways={ways} /></h2>
      </div>
      {choices && <ChoicesPart {...choices} list={words.list!} />}
    </section>
    {children}
    {split && <SplitPart {...split} list={words.list!} />}
    <div data-v="ins.answer.how"><How {...how} said={{ ...measured, link: words.how }} /></div>
  </>
);

export type GoesData = { groups: (Count & { ways?: Record<'count' | 'of', Way[]> })[] } | { waits: string };
export interface GoesWords { title: string; word: string; counted: string; note: string }
export const GoesPart = ({ found, words }: { found: GoesData; words: GoesWords }) => (
  <section className="wl-page-insights__section" aria-labelledby="goes-with">
    <div className="wl-page-insights__head"><h2 className="wl-page-logbook__title" id="goes-with">{words.title}</h2></div>
    <div data-v="ans.goes">{'groups' in found ? <><TwoCounts groups={found.groups} word={words.word} counted={words.counted} show={(n, id, which) => <Numbers text={`${n}`} ways={found.groups.find((g) => g.id === id)!.ways?.[which]} />} /><p className="wl-page-insights__sub">{words.note}</p></> : <p className="wl-page-logbook__quiet">{found.waits}</p>}</div>
  </section>
);

export interface HabitData { title: string; signs: Signs; row: Omit<FormTapeProps, 'children'> & { id: string; before: string; value: string; after: string }; }
export const HabitPart = ({ title, signs, row: { id: _, before, value, after, ...tape } }: HabitData) => (
  <section className="wl-page-insights__section" aria-labelledby="habit">
    <div className="wl-page-insights__head"><h2 className="wl-page-logbook__title" id="habit">{title}</h2></div>
    <ChartKey signs={signs} />
    <div data-v="ans.habit"><FormTape {...tape}>{before}{value && <> <b>{value}</b></>}{after}</FormTape></div>
  </section>
);
