import type { ReactNode } from 'react';
import { Button } from '../base/Button.tsx';
import { Icon } from '../base/Icon.tsx';
import { LeadValue } from '../base/LeadValue.tsx';
import { Sentence } from '../base/Sentence.tsx';
import { EveningSlip, type EveningSlipProps, type SlipNow } from '../data/EveningSlip.tsx';
import { EveningSteps, type EveningStepsProps } from '../data/EveningSteps.tsx';
import { TrendLine, type TrendLineProps } from '../data/TrendLine.tsx';
import { UsualStrip, type UsualStripProps } from '../data/UsualStrip.tsx';
import { usePhone } from '../lib/phone.ts';
import { nothing, Numbers, type Way } from './bookParts.tsx';

/** The top of a flight as it was worked out once, with what is pressed on it (testing/topScene.ts). */
export interface HeroData {
  id: string; head: string; say: string | null; noSlip: string | null; stands: number | null; high?: number | null; here: EveningSlipProps['here'];
  lead: { figure: string | null; unit?: string; sign?: string; landing: boolean };
  strip: (UsualStripProps & { value: string | null; label: string }) | null;
  chosen?: { last: (Pick<TrendLineProps, 'head' | 'points' | 'scale' | 'side' | 'goal' | 'signs'> & { title: string; label: string }) | null; open: string; ask: string | null; back: string };
  slip: (Omit<EveningSlipProps, 'here' | 'value' | 'press' | 'onPick'> & { notes: string[] }) | null;
  part?: NonNullable<EveningSlipProps['value']>;
  now?: { wind: SlipNow['wind']; values: SlipNow['values']; ground: boolean; says: string[]; moves?: { from: number; to: number; now: number; name: string; words: string }; state?: { reading: string } | { unread: string; second: string; again: string } };
  inside?: { steps: EveningStepsProps | null; rows: { id: string; name: string; text: string; under?: string; ways?: Way[] }[]; notes: string[] };
  notes: { kind: string; name: string; text: string }[];
}

const Explored = ({ chosen: { last, open }, id, wire }: { chosen: NonNullable<HeroData['chosen']>; id: string; wire: string }) => last && (
  <div className="wl-page-insights__explored" data-v={`${wire}.dots`}>
    <p className="wl-page-logbook__quiet">{last.title}</p>
    <TrendLine {...last} form="dots" label={() => last.label} value={id} press={`${wire}.dots.pick`} onPick={nothing} onOpen={nothing} open={{ text: open, press: `${wire}.dots.open` }} stays={id} />
  </div>
);
const Onward = ({ chosen: { ask, back }, wire }: { chosen: NonNullable<HeroData['chosen']>; wire: string }) => (
  <div className="wl-page-insights__ways">
    {ask && <Button kind="link" start press={`${wire}.ask`} onPress={nothing}>{ask}<Icon name="chevron-right" size={18} /></Button>}
    <Button kind="link" start press={`${wire}.different`} onPress={nothing}>{back}</Button>
  </div>
);
const Inside = ({ inside: { steps, rows, notes }, wire }: { inside: NonNullable<HeroData['inside']>; wire: string }) => (
  <div className="wl-page-insights__inside" data-v={`${wire}.inside`}>
    {steps && <div data-v="ev.steps"><EveningSteps {...steps} /></div>}
    {rows.length > 0 && (
      <dl>{rows.map((r) => (
        <div className="wl-page-insights__piece" key={r.id}>
          <dt className="wl-page-logbook__quiet">{r.name}</dt>
          <dd><b>{r.text}</b>{r.under && <> <span className="wl-page-logbook__quiet"><Numbers text={r.under} ways={r.ways} /></span></>}</dd>
        </div>
      ))}</dl>
    )}
    {notes.map((text) => <p className="wl-page-logbook__quiet" key={text}>{text}</p>)}
  </div>
);

/** `last` missing: it is still to be read. */
export function HeroPart({ last, head, wire, headId, own, children }: { last?: HeroData; head: string; wire: 'ins.last' | 'fl'; headId: string; own?: true; children: ReactNode }) {
  const phone = usePhone(), { landing = false, ...lead } = last?.lead ?? { figure: null }, { now, slip, strip } = last ?? {};
  const explored = last?.chosen?.last && <Explored chosen={last.chosen} id={last.id} wire={wire} />, moves = now?.moves, at = moves && Array.from({ length: moves.to - moves.from + 1 }, (_, i) => moves.from + i);
  return (
    <section className="wl-page-logbook__all wl-page-insights__last" aria-labelledby={headId}>
      <div className="wl-page-insights__landing">
        <h2 className="wl-page-logbook__quiet" id={headId} tabIndex={own && -1} data-v={`${wire}.head`}>{head}</h2>
        {last && <LeadValue wraps wire={landing ? 'ins.g' : `${wire}.lead`} {...lead} state={'sign' in lead && lead.sign ? 'sign' : 'ok'} />}
        {last?.say && <div data-v={`${wire}.say`}><Sentence>{last.say}</Sentence></div>}
        {!phone && explored}
        {children}
        {last?.chosen && <Onward chosen={last.chosen} wire={wire} />}
      </div>
      {strip && <div className="wl-page-insights__usual" data-v={`${wire}.usual`}><UsualStrip signs={strip.signs} note={strip.note} rows={strip.rows.map((r) => ({ ...r, say: () => '' }))} pick={{ value: strip.value, press: `${wire}.value`, label: strip.label, onPick: nothing }} under={phone && explored} /></div>}
      {last && (
        <div className="wl-page-insights__wide" data-v={`${wire}.profile`}>
          {slip ? (
            <EveningSlip {...slip} value={last.part ?? null} here={last.here} press={`${wire}.part`} onPick={nothing} aircraft={last.stands} high={last.high} moves={at && { at, now: moves.now, name: moves.name, words: moves.words, press: `${wire}.move`, onPick: nothing }}
              now={now && { wire: `${wire}.now`, wind: now.wind, values: now.values, ground: now.ground, children: (
                <>
                  {now.says.map((text) => <p className="wl-page-logbook__quiet" key={text}>{text}</p>)}
                  {now.state && 'reading' in now.state && <Sentence tone="working" icon="logbook">{now.state.reading}</Sentence>}
                  {now.state && 'unread' in now.state && <div className="wl-page-logbook__group"><Sentence tone="failed" icon="failed" second={now.state.second}>{now.state.unread}</Sentence><div><Button kind="quiet" press={`${wire}.move.again`} onPress={nothing}>{now.state.again}</Button></div></div>}
                </>
              ) }}>
              {last.inside ? <Inside inside={last.inside} wire={wire} /> : null}
            </EveningSlip>
          ) : <p>{last.noSlip}</p>}
          {slip?.notes.map((n) => <p className="wl-page-logbook__quiet" key={n}>{n}</p>)}
        </div>
      )}
      {last && last.notes.length > 0 && <div className="wl-page-insights__wide wl-page-insights__notes" data-v={`${wire}.notes`}>{last.notes.map((n) => <p key={n.kind}><b>{n.name}</b> {n.text}</p>)}</div>}
    </section>
  );
}
