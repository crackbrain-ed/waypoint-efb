// The top of Insights and of the page of a flight: what was different, its values beside what is usual, its evening over the plan, and two notes.
import type { ReactNode } from 'react';
import { stripWords, type LastFlight } from '../../stage/insights/last.ts';
import { slipWords } from '../../stage/insights/slip.ts';
import { LeadValue } from '../../ui/base/LeadValue.tsx';
import { Sentence } from '../../ui/base/Sentence.tsx';
import { EveningSlip, type EveningSlipProps } from '../../ui/data/EveningSlip.tsx';
import { UsualStrip } from '../../ui/data/UsualStrip.tsx';
import { skylineOf } from '../../ui/lib/skyline.ts';
import { useKept } from './useKept.ts';

const drawing = (code: string | null) => (code === null ? null : skylineOf(code).replace('sky-', ''));

/** `last` null: it is still to be read, and `children` say so. `wire` begins the names of its values, and `own`: its heading takes the focus on a page of its own. */
export function Hero({ last, head, wire, headId, own, children }: { last: LastFlight | null; head: string; wire: 'ins.last' | 'fl'; headId: string; own?: true; children: ReactNode }) {
  // The part that was pressed is that of one flight: the next one begins with none.
  const [picked, pick] = useKept<string | null>('last.part', null), at = last && `${last.id} `, part = at && picked?.startsWith(at) ? picked.slice(at.length) : null;
  const slip = last?.slip, chosen = slip && part !== null && (part === 'stand' || part in slip.parts) ? part as EveningSlipProps['value'] : null;
  return (
    <section className="wl-page-logbook__all wl-page-insights__last" aria-labelledby={headId}>
      <div className="wl-page-insights__landing">
        <h2 className="wl-page-logbook__quiet" id={headId} tabIndex={own && -1} data-v={`${wire}.head`}>{head}</h2>
        {last && <LeadValue wraps wire={last.lead.landing ? 'ins.g' : `${wire}.lead`} figure={last.lead.figure} unit={last.lead.unit} sign={last.lead.sign} state={last.lead.sign ? 'sign' : 'ok'} />}
        {last?.say && <div data-v={`${wire}.say`}><Sentence>{last.say}</Sentence></div>}
        {children}
      </div>
      {last?.strip && <div className="wl-page-insights__usual" data-v={`${wire}.usual`}><UsualStrip {...stripWords} {...last.strip} /></div>}
      {last && (
        <div className="wl-page-insights__wide" data-v={`${wire}.profile`}>
          {slip ? <EveningSlip {...slipWords} {...slip} cities={{ from: drawing(last.ends.from), to: drawing(last.ends.to) }} value={chosen} press={`${wire}.part`} onPick={(one) => pick(`${last.id} ${one}`)} /> : <p>{last.noSlip}</p>}
          {slip?.notes.map((n) => <p className="wl-page-logbook__quiet" key={n}>{n}</p>)}
        </div>
      )}
      {last && last.notes.length > 0 && <div className="wl-page-insights__wide wl-page-insights__notes" data-v={`${wire}.notes`}>{last.notes.map((n) => <p key={n.kind}><b>{n.name}</b> {n.text}</p>)}</div>}
    </section>
  );
}
