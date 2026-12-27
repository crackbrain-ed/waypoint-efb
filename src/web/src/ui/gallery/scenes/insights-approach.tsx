import { useLayoutEffect } from 'react';
import book from '../../../../../../design-system/line/scenes/logbook.json';
import data from '../../../../../../design-system/line/scenes/insights-approach.json';
import { Button } from '../../base/Button.tsx';
import { Icon } from '../../base/Icon.tsx';
import { Sentence } from '../../base/Sentence.tsx';
import { ApproachLanes, type ApproachLanesProps } from '../../data/ApproachLanes.tsx';
import { GateDots, type GateDotsProps } from '../../data/GateDots.tsx';
import { apart } from '../apart.ts';
import { BookPage, checkBook, type BookFrame } from '../bookPage.tsx';
import { How, nothing, type HowFacts, type HowWords } from '../bookParts.tsx';
import { flown } from '../flown.ts';
import { LANES } from '../recorded.ts';

/** Approach in depth, from words that were worked out once; the points are those of flown.ts. pages/logbook/approachScene.test.ts holds both to the page. */
interface Drawn {
  sub: string | null; line: string; how: HowFacts;
  reading?: string; unread?: string; none?: string;
  depth?: Pick<ApproachLanesProps, 'label' | 'signs'> & { height: object; speed: object; config: Omit<ApproachLanesProps['config'], 'step'>; reads: { icon: string; name: string; text: string }[] };
  gates?: Omit<GateDotsProps, 'label' | 'whole'> & { label: string; title: string; say: string; how: HowFacts };
}
const { frame, measured } = book as unknown as { frame: BookFrame; measured: HowWords };
const { words, chart, step, drawn } = data as unknown as { words: Record<'back' | 'title' | 'unread' | 'again' | 'reads' | 'few', string>; chart: Pick<ApproachLanesProps, 'height' | 'speed' | 'gates' | 'ends' | 'head' | 'empty'>; step: { text: string; short: string }; drawn: Record<string, Drawn> };
const stepOf = (n: number) => ({ text: step.text.replace('#', `${n}`), short: step.short.replace('#', `${n}`) });

/** `foot` is the whole one from its lower end. */
const of = (view: string) => (view === 'foot' ? 'ten' : view);
export const views = [...Object.keys(drawn), 'foot'];
/** Only the ring moves, and it keeps its still picture itself. */
export const stillElsewhere = true;
/** Every view is measured at every size. The pictures of the whole one are kept at all, of the others wide and on a phone. */
export const kept = Object.fromEntries(views.filter((v) => v !== 'ten').map((v) => [v, [[1280, 800], [390, 844]] as [number, number][]]));

export default function Scene({ view = 'ten' }: { view?: string }) {
  const { sub, line, how, reading, unread, none, depth, gates } = drawn[of(view)];
  useLayoutEffect(() => {
    if (view !== 'foot') return;
    // The pictures are taken in one page of many sizes, and a chart takes its height a moment later.
    const main = document.querySelector('main')!, down = () => { main.scrollTop = main.scrollHeight; }, sizes = new ResizeObserver(down);
    down();
    for (const part of [main, ...main.children]) sizes.observe(part);
    return () => sizes.disconnect();
  }, [view]);
  return (
    <BookPage frame={frame} tab="home">
      <section className="wl-page-insights__section" aria-labelledby="approach">
        <div><Button kind="link" icon="chevron-left" press="app.back" onPress={nothing}>{words.back}</Button></div>
        <div className="wl-page-insights__head">
          <h2 className="wl-page-logbook__title" id="approach" tabIndex={-1}>{words.title}</h2>
          <div data-v="app.how"><How {...how} said={measured} /></div>
          {sub && <p className="wl-page-insights__sub">{sub}</p>}
          <p className="wl-page-insights__sub">{line}</p>
        </div>
      </section>
      {unread && <div className="wl-page-logbook__group"><Sentence tone="failed" icon="failed" second={unread}>{words.unread}</Sentence><div><Button press="app.again" onPress={nothing}>{words.again}</Button></div></div>}
      {reading && <Sentence tone="working" icon="stage-approach">{reading}</Sentence>}
      {none && <Sentence>{none}</Sentence>}
      {depth && (
        <div className="wl-page-logbook">
          <div className="wl-page-insights__lanes" data-v="app.height"><div data-v="app.speed"><div data-v="app.config">
            <ApproachLanes {...chart} label={depth.label} approaches={flown[of(view)]} height={{ ...chart.height, ...depth.height }} speed={{ ...chart.speed, ...depth.speed }} config={{ ...depth.config, step: stepOf }} say={LANES.say} signs={depth.signs} />
          </div></div></div>
          <div className="wl-page-insights__beside">
            <section className="wl-page-insights__section" aria-labelledby="approach-reads">
              <div className="wl-page-insights__head"><h2 className="wl-page-logbook__title" id="approach-reads">{words.reads}</h2></div>
              <div data-v="app.reads">{depth.reads.length ? <ul>{depth.reads.map((r) => <li className="wl-page-insights__read" key={r.name}><Icon name={r.icon} /><span><b>{r.name}</b> {r.text}</span></li>)}</ul> : <p className="wl-page-logbook__quiet">{words.few}</p>}</div>
            </section>
            {gates && (
              <section className="wl-page-insights__section" aria-labelledby="approach-gates">
                <div className="wl-page-insights__head"><h2 className="wl-page-logbook__title" id="approach-gates">{gates.title}</h2><How {...gates.how} said={measured} /></div>
                <div data-v="app.gates"><GateDots {...gates} label={() => gates.label} whole /><p className="wl-page-insights__sub">{gates.say}</p></div>
              </section>
            )}
          </div>
        </div>
      )}
    </BookPage>
  );
}

/** Every approach has its lines, every flight its two gates, no word lies on another, and nothing of the lanes reaches into what stands beside them. */
export function check(view = 'ten'): string[] {
  const wrong = [...checkBook(), ...apart()], { gates } = drawn[of(view)], count = (what: string) => document.querySelectorAll(what).length;
  const lines = count('.wl-page-insights__lanes svg.wl-chart .wl-chart__line'), wanted = { ten: 20, foot: 20, 'less recorded': 8, one: 2 }[view] ?? 0;
  if (lines !== wanted) wrong.push(`${lines} lines, not ${wanted}`);
  const dots = count('[data-v="app.gates"] svg.wl-chart circle');
  if (dots !== (gates ? gates.flights.length * 2 : 0)) wrong.push(`${dots} gates`);
  const [lanes, beside] = ['lanes', 'beside'].map((n) => document.querySelector(`.wl-page-insights__${n}`)?.getBoundingClientRect());
  if (lanes && beside && lanes.right > beside.left && lanes.bottom > beside.top) wrong.push('the lanes reach into what stands beside them');
  return wrong;
}
