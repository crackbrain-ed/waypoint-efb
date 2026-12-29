import { useLayoutEffect, useState } from 'react';
import book from '../../../../../../design-system/line/scenes/logbook.json';
import data from '../../../../../../design-system/line/scenes/insights-approach.json';
import { Button } from '../../base/Button.tsx';
import { Icon } from '../../base/Icon.tsx';
import { Sentence } from '../../base/Sentence.tsx';
import { ApproachLanes, type ApproachLanesProps } from '../../data/ApproachLanes.tsx';
import { GateDots, type GateDotsProps } from '../../data/GateDots.tsx';
import { AnswerFrame, GoesPart, HabitPart, type FrameData, type FrameWords, type GoesData, type GoesWords, type HabitData } from '../answerParts.tsx';
import { apart } from '../apart.ts';
import { BookPage, checkBook, type BookFrame } from '../bookPage.tsx';
import { How, nothing, type HowFacts, type HowWords } from '../bookParts.tsx';
import { flown } from '../flown.ts';
import { LANES } from '../recorded.ts';

/** Am I stable at 1,000 ft, from words that were worked out once; the points are those of flown.ts. pages/logbook/approachScene.test.ts holds both to the page. */
interface Drawn {
  frame: FrameData;
  sub: string | null; line: string; how: HowFacts;
  reading?: string; unread?: { says: string; why?: string }; none?: string;
  depth?: Pick<ApproachLanesProps, 'label' | 'signs' | 'band'> & { height: object; speed: object; config: Omit<ApproachLanesProps['config'], 'step'>; reads: { icon: string; name: string; text: string }[]; over: string | null };
  /** What stands only while the question has an answer. */
  told?: { out: string[]; goes: GoesData; habit: HabitData | null };
  gates?: Omit<GateDotsProps, 'label' | 'whole' | 'pick'> & { label: string; title: string; say: string; how: HowFacts };
}
const { frame, measured } = book as unknown as { frame: BookFrame; measured: HowWords };
const { words, around, goesWords, chart, step, drawn } = data as unknown as {
  words: Record<'title' | 'again' | 'reads' | 'few' | 'out' | 'open', string>; around: FrameWords; goesWords: GoesWords; chart: Pick<ApproachLanesProps, 'height' | 'speed' | 'gates' | 'ends' | 'head' | 'empty'>; step: { text: string; short: string }; drawn: Record<string, Drawn>;
};
const stepOf = (n: number) => ({ text: step.text.replace('#', `${n}`), short: step.short.replace('#', `${n}`) });

/** `foot` is the whole one from its lower end. */
const of = (view: string) => (view === 'foot' ? 'usual' : view.startsWith('all ') ? 'all' : view);
/** The place a view begins at; none is the lower end. */
const FROM: Record<string, string> = { foot: '', 'all lanes': 'approach', 'all gates': 'approach-gates', 'all foot': '' };
export const views = [...Object.keys(drawn), ...Object.keys(FROM)];
/** Only the ring moves, and it keeps its still picture itself. */
export const stillElsewhere = true;
/** Every view is measured at every size. The pictures of the whole one are kept at all, of the others wide and on a phone. */
export const kept = Object.fromEntries(views.filter((v) => v !== 'usual').map((v) => [v, [[1280, 800], [390, 844]] as [number, number][]]));

export default function Scene({ view = 'usual' }: { view?: string }) {
  const { frame: around1, sub, line, how, reading, unread, none, depth, gates, told } = drawn[of(view)], newest = gates?.flights.at(-1), [picked, pick] = useState<string | null>(null);
  useLayoutEffect(() => {
    if (!(view in FROM)) return;
    // The pictures are taken in one page of many sizes, and a chart takes its height a moment later.
    const main = document.querySelector('main')!, down = () => { main.scrollTop = FROM[view] ? main.scrollTop + document.getElementById(FROM[view])!.getBoundingClientRect().top - main.getBoundingClientRect().top : main.scrollHeight; }, sizes = new ResizeObserver(down);
    down();
    for (const part of [main, ...main.children]) sizes.observe(part);
    return () => sizes.disconnect();
  }, [view]);
  return (
    <BookPage frame={frame} tab="home">
      <AnswerFrame {...around1} words={around} measured={measured}>
        <section className="wl-page-insights__section" aria-labelledby="approach">
          <div className="wl-page-insights__head">
            <h2 className="wl-page-logbook__title" id="approach">{words.title}</h2>
            <div data-v="app.how"><How {...how} said={measured} /></div>
            {sub && <p className="wl-page-insights__sub">{sub}</p>}
            <p className="wl-page-insights__sub">{line}</p>
          </div>
        </section>
        <div className="wl-page-logbook">
          <div className="wl-page-insights__lanes">
            {unread && <div className="wl-page-logbook__group"><Sentence tone="failed" icon="failed" second={unread.why}>{unread.says}</Sentence><div><Button press="app.again" onPress={nothing}>{words.again}</Button></div></div>}
            {reading && <Sentence tone="working" icon="stage-approach">{reading}</Sentence>}
            {none && <Sentence>{none}</Sentence>}
            {depth && (
              <div data-v="app.height"><div data-v="app.speed"><div data-v="app.config">
                <ApproachLanes {...chart} label={depth.label} approaches={flown[of(view)]} band={depth.band} height={{ ...chart.height, ...depth.height }} speed={{ ...chart.speed, ...depth.speed }} config={{ ...depth.config, step: stepOf }} say={LANES.say} signs={depth.signs} />
              </div></div></div>
            )}
          </div>
          <div className="wl-page-insights__beside">
            {depth && (
              <section className="wl-page-insights__section" aria-labelledby="approach-reads">
                <div className="wl-page-insights__head"><h2 className="wl-page-logbook__title" id="approach-reads">{words.reads}</h2></div>
                <div data-v="app.reads">{depth.reads.length ? <ul>{depth.reads.map((r) => <li className="wl-page-insights__read" key={r.name}><Icon name={r.icon} /><span><b>{r.name}</b> {r.text}</span></li>)}</ul> : <p className="wl-page-logbook__quiet">{words.few}</p>}</div>
                {depth.over && <p className="wl-page-insights__sub">{depth.over}</p>}
              </section>
            )}
            {told && (
              <>
                <section className="wl-page-insights__section" aria-labelledby="approach-out">
                  <div className="wl-page-insights__head"><h2 className="wl-page-logbook__title" id="approach-out">{words.out}</h2></div>
                  <div data-v="app.out">{told.out.map((text) => <p key={text}>{text}</p>)}</div>
                </section>
                <GoesPart found={told.goes} words={goesWords} />
              </>
            )}
          </div>
          {gates && newest && <section className="wl-page-insights__section wl-page-logbook__wide" aria-labelledby="approach-gates">
            <div className="wl-page-insights__head"><h2 className="wl-page-logbook__title" id="approach-gates">{gates.title}</h2><How {...gates.how} said={measured} /></div>
            <div data-v="app.gates">
              <GateDots {...gates} label={() => (told ? gates.label : gates.title)} whole pick={{ value: picked ?? newest.id, press: 'app.gates.pick', onPick: pick, onOpen: nothing, open: { text: words.open, press: 'app.gates.open' } }} />
              {gates.flights.length === 1 && <Button kind="link" beside press="app.gates.open" onPress={nothing}>{words.open}</Button>}
              {told && <p className="wl-page-insights__sub">{gates.say}</p>}
            </div>
          </section>}
          {told && <div className="wl-page-logbook__narrow">{told.habit && <HabitPart {...told.habit} />}</div>}
        </div>
      </AnswerFrame>
    </BookPage>
  );
}

/** Many approaches are one band and fewer are lines, every flight has its two gates, no word lies on another, and nothing of the lanes reaches into what stands beside them. */
export function check(view = 'usual'): string[] {
  const wrong = [...checkBook(), ...apart()], { gates } = drawn[of(view)], count = (what: string) => document.querySelectorAll(what).length;
  const lines = count('.wl-page-insights__lanes svg.wl-chart:not(.wl-chart__swatch) .wl-chart__line'), wanted = { usual: 2, all: 2, ten: 20, waits: 20, "can't tell": 8, 'less recorded': 8, one: 2 }[of(view)] ?? 0, bands = count('.wl-page-insights__lanes svg.wl-chart:not(.wl-chart__swatch) .wl-approach-lanes__usual');
  if (lines !== wanted) wrong.push(`${lines} lines, not ${wanted}`);
  if (bands !== (['usual', 'all'].includes(of(view)) ? 2 : 0)) wrong.push(`${bands} bands of what is usual`);
  const dots = count('[data-v="app.gates"] svg.wl-chart circle');
  if (dots !== (gates?.flights.length ?? 0) * 2) wrong.push(`${dots} gates`);
  const [lanes, beside] = ['lanes', 'beside'].map((n) => document.querySelector(`.wl-page-insights__${n}`)?.getBoundingClientRect());
  if (lanes && beside && lanes.right > beside.left && lanes.bottom > beside.top) wrong.push('the lanes reach into what stands beside them');
  return wrong;
}
