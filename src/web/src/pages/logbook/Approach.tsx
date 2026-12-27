// Am I stable at 1,000 ft? Approach in depth: the last approaches on one axis, what they show, what was out at the gates, and what goes with it.
import { useCallback } from 'react';
import { readingWords } from '../../reading.ts';
import { chart, gatesOf, headOf, howApproach, howGates, inDepth, noneSay, outOf, READ, words, written } from '../../stage/insights/approach.ts';
import { Button } from '../../ui/base/Button.tsx';
import { Icon } from '../../ui/base/Icon.tsx';
import { Sentence } from '../../ui/base/Sentence.tsx';
import { ApproachLanes } from '../../ui/data/ApproachLanes.tsx';
import { GateDots } from '../../ui/data/GateDots.tsx';
import type { AnswerProps } from './answerPart.ts';
import { GoesWith, Habit } from './GoesWith.tsx';
import { Measured } from './Measured.tsx';
import { useApproaches } from './useApproaches.ts';
import { useKept, useReading } from './useKept.ts';

export default function Approach({ view, lost, approaches, page, open }: AnswerProps<'stable'>) {
  const { type } = view.answers, read = useCallback(() => (type === null ? approaches() : approaches(type, READ)), [approaches, type]);
  const { flown, failed, again } = useApproaches(read, view.logbook[0]?.id), { sub, line } = headOf(flown), depth = flown && inDepth(flown, view.today), gates = gatesOf(page, view), out = outOf(page, view);
  const [picked, pick] = useKept<string | null>('app.gates', null), newest = gates?.flights.at(-1);
  useReading(!flown && !failed);
  return (
    <>
      <section className="wl-page-insights__section" aria-labelledby="approach">
        <div className="wl-page-insights__head">
          <h2 className="wl-page-logbook__title" id="approach">{words.title}</h2>
          <div data-v="app.how"><Measured {...howApproach(view)} /></div>
          {sub && <p className="wl-page-insights__sub">{sub}</p>}
          <p className="wl-page-insights__sub">{line}</p>
        </div>
      </section>
      <div className="wl-page-logbook">
        <div className="wl-page-insights__lanes">
          {failed && (
            <div className="wl-page-logbook__group">
              <Sentence tone="failed" icon="failed" second={failed}>{words.unread}</Sentence>
              <div><Button kind={flown ? 'quiet' : 'filled'} press="app.again" disabled={lost} onPress={again}>{words.again}</Button></div>
            </div>
          )}
          {!flown && !failed && <Sentence tone="working" icon="stage-approach" work={!lost}>{readingWords('approaches')}</Sentence>}
          {flown && !depth && <Sentence>{noneSay(flown.leftOut)}</Sentence>}
          {flown && depth && (
            <div data-v="app.height"><div data-v="app.speed"><div data-v="app.config">
              <ApproachLanes {...chart} label={depth.label} approaches={flown.approaches} height={{ ...chart.height, ...depth.height }} speed={{ ...chart.speed, ...depth.speed }} config={{ ...depth.config, step: written.step }} say={written.say} signs={depth.signs} />
            </div></div></div>
          )}
        </div>
        <div className="wl-page-insights__beside">
          {depth && (
            <section className="wl-page-insights__section" aria-labelledby="approach-reads">
              <div className="wl-page-insights__head"><h2 className="wl-page-logbook__title" id="approach-reads">{words.reads}</h2></div>
              <div data-v="app.reads">{depth.reads.length ? <ul>{depth.reads.map((r) => <li className="wl-page-insights__read" key={r.name}><Icon name={r.icon} /><span><b>{r.name}</b> {r.text}</span></li>)}</ul> : <p className="wl-page-logbook__quiet">{words.few}</p>}</div>
            </section>
          )}
          <section className="wl-page-insights__section" aria-labelledby="approach-out">
            <div className="wl-page-insights__head"><h2 className="wl-page-logbook__title" id="approach-out">{words.out}</h2></div>
            <div data-v="app.out">{out.map((text) => <p key={text}>{text}</p>)}</div>
          </section>
          <GoesWith pair={page.descent} />
        </div>
        {gates && newest && (
          <section className="wl-page-insights__section wl-page-logbook__wide" aria-labelledby="approach-gates">
            <div className="wl-page-insights__head"><h2 className="wl-page-logbook__title" id="approach-gates">{gates.title}</h2><Measured {...howGates(view)} /></div>
            <div data-v="app.gates">
              <GateDots {...gates} label={() => gates.label} whole pick={{ value: picked ?? newest.id, press: 'app.gates.pick', onPick: pick, onOpen: open, open: { text: words.open, press: 'app.gates.open' } }} />
              {/* One flight alone is not chosen from others, so its way on stands under it. */}
              {gates.flights.length === 1 && <Button kind="link" beside press="app.gates.open" onPress={() => open(newest.id)}>{words.open}</Button>}
              <p className="wl-page-insights__sub">{gates.say}</p>
            </div>
          </section>
        )}
        <div className="wl-page-logbook__narrow"><Habit view={view} of="approach" /></div>
      </div>
    </>
  );
}
