// Approach in depth, one press from Insights: the last approaches on one axis, what they show, and the gates of the last flights.
import { readingWords } from '../../reading.ts';
import { chart, gatesOf, headOf, howApproach, howGates, inDepth, noneSay, words, written } from '../../stage/insights/approach.ts';
import { Button } from '../../ui/base/Button.tsx';
import { Icon } from '../../ui/base/Icon.tsx';
import { Sentence } from '../../ui/base/Sentence.tsx';
import { ApproachLanes } from '../../ui/data/ApproachLanes.tsx';
import { GateDots } from '../../ui/data/GateDots.tsx';
import { Measured } from './Measured.tsx';
import type { TabProps } from './tab.ts';
import { useApproaches } from './useApproaches.ts';
import { useReading } from './useKept.ts';

export default function Approach({ view, lost, approaches, up }: TabProps) {
  const { flown, failed, again } = useApproaches(approaches, view.logbook[0]?.id), { sub, line } = headOf(flown), depth = flown && inDepth(flown, view.today), gates = depth && gatesOf(view);
  useReading(!flown && !failed);
  return (
    <>
      <section className="wl-page-insights__section" aria-labelledby="approach">
        <div><Button kind="link" icon="chevron-left" press="app.back" onPress={up}>{words.back}</Button></div>
        <div className="wl-page-insights__head">
          <h2 className="wl-page-logbook__title" id="approach" tabIndex={-1}>{words.title}</h2>
          <div data-v="app.how"><Measured {...howApproach(view)} /></div>
          {sub && <p className="wl-page-insights__sub">{sub}</p>}
          <p className="wl-page-insights__sub">{line}</p>
        </div>
      </section>
      {failed && (
        <div className="wl-page-logbook__group">
          <Sentence tone="failed" icon="failed" second={failed}>{words.unread}</Sentence>
          <div><Button kind={flown ? 'quiet' : 'filled'} press="app.again" disabled={lost} onPress={again}>{words.again}</Button></div>
        </div>
      )}
      {!flown && !failed && <Sentence tone="working" icon="stage-approach" work={!lost}>{readingWords('approaches')}</Sentence>}
      {flown && !depth && <Sentence>{noneSay(flown.leftOut)}</Sentence>}
      {flown && depth && (
        <div className="wl-page-logbook">
          <div className="wl-page-insights__lanes" data-v="app.height"><div data-v="app.speed"><div data-v="app.config">
            <ApproachLanes {...chart} label={depth.label} approaches={flown.approaches} height={{ ...chart.height, ...depth.height }} speed={{ ...chart.speed, ...depth.speed }} config={{ ...depth.config, step: written.step }} say={written.say} signs={depth.signs} />
          </div></div></div>
          <div className="wl-page-insights__beside">
            <section className="wl-page-insights__section" aria-labelledby="approach-reads">
              <div className="wl-page-insights__head"><h2 className="wl-page-logbook__title" id="approach-reads">{words.reads}</h2></div>
              <div data-v="app.reads">{depth.reads.length ? <ul>{depth.reads.map((r) => <li className="wl-page-insights__read" key={r.name}><Icon name={r.icon} /><span><b>{r.name}</b> {r.text}</span></li>)}</ul> : <p className="wl-page-logbook__quiet">{words.few}</p>}</div>
            </section>
            {gates && (
              <section className="wl-page-insights__section" aria-labelledby="approach-gates">
                <div className="wl-page-insights__head"><h2 className="wl-page-logbook__title" id="approach-gates">{gates.title}</h2><Measured {...howGates(view)} /></div>
                <div data-v="app.gates"><GateDots {...gates} label={() => gates.label} whole /><p className="wl-page-insights__sub">{gates.say}</p></div>
              </section>
            )}
          </div>
        </div>
      )}
    </>
  );
}
