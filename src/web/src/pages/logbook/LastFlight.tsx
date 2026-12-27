// The last flight: what was different, its values beside what is usual, its evening over the plan, and two notes.
import { lastFlight, lastWords, stripWords } from '../../stage/insights/last.ts';
import { slipWords } from '../../stage/insights/slip.ts';
import { Button } from '../../ui/base/Button.tsx';
import { LeadValue } from '../../ui/base/LeadValue.tsx';
import { Sentence } from '../../ui/base/Sentence.tsx';
import { EveningSlip, type EveningSlipProps } from '../../ui/data/EveningSlip.tsx';
import { UsualStrip } from '../../ui/data/UsualStrip.tsx';
import { skylineOf } from '../../ui/lib/skyline.ts';
import type { TabProps } from './tab.ts';
import { useKept } from './useKept.ts';

const drawing = (code: string | null) => (code === null ? null : skylineOf(code).replace('sky-', ''));

export function LastFlight({ view, open, down }: Pick<TabProps, 'view' | 'open' | 'down'>) {
  // The part that was pressed is that of one flight: the next one begins with none.
  const [picked, pick] = useKept<{ id: string; part: EveningSlipProps['value'] } | null>('last.part', null), last = lastFlight(view);
  if (!last) return null;
  const { id, lead: { landing, ...lead }, say, strip, slip, noSlip, notes, ends } = last;
  return (
    <section className="wl-page-logbook__all wl-page-insights__last" aria-labelledby="last-flight">
      <div className="wl-page-insights__landing">
        <h2 className="wl-page-logbook__quiet" id="last-flight" data-v="ins.last.head">{last.head}</h2>
        <LeadValue wraps wire={landing ? 'ins.g' : 'ins.last.lead'} {...lead} state={lead.sign ? 'sign' : 'ok'} />
        {say && <div data-v="ins.last.say"><Sentence>{say}</Sentence></div>}
        <div className="wl-page-insights__presses">
          <Button kind="quiet" press="ins.last.flight" onPress={() => down({ tab: 'logbook', flight: id })}>{lastWords.flight}</Button>
          <Button kind="quiet" press="ins.last.open" onPress={() => open(id)}>{lastWords.open}</Button>
        </div>
      </div>
      {strip && <div className="wl-page-insights__usual" data-v="ins.last.usual"><UsualStrip {...stripWords} {...strip} /></div>}
      <div className="wl-page-insights__wide" data-v="ins.last.profile">
        {slip ? <EveningSlip {...slipWords} {...slip} cities={{ from: drawing(ends.from), to: drawing(ends.to) }} value={picked?.id === id ? picked.part : null} press="ins.last.part" onPick={(part) => pick({ id, part })} /> : <p>{noSlip}</p>}
        {slip?.notes.map((n) => <p className="wl-page-logbook__quiet" key={n}>{n}</p>)}
      </div>
      {notes.length > 0 && <div className="wl-page-insights__wide wl-page-insights__notes" data-v="ins.last.notes">{notes.map((n) => <p key={n.kind}><b>{n.name}</b> {n.text}</p>)}</div>}
    </section>
  );
}
