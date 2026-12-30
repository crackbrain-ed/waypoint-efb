// The top of Insights and of the page of a flight: what was different, its values beside what is usual, its evening over the plan, and two notes.
// Its values, the parts of its evening and the line are pressed: the choices are those of one flight, and a page that is opened anew has none.
import { useCallback, useMemo, useRef, type ReactNode } from 'react';
import { stripWords, type LastFlight } from '../../stage/insights/last.ts';
import { minuteWords, nowOf, placesOf, standing, timeAt } from '../../stage/insights/minutes.ts';
import { streamOf } from '../../stage/insights/stream.ts';
import { slipWords, spanOf, type Part } from '../../stage/insights/slip.ts';
import type { Account, FlightPage, MeasureId, UsualOfFlight } from '../../state.ts';
import { Button } from '../../ui/base/Button.tsx';
import { LeadValue } from '../../ui/base/LeadValue.tsx';
import { Sentence } from '../../ui/base/Sentence.tsx';
import { EveningSlip } from '../../ui/data/EveningSlip.tsx';
import { UsualStrip } from '../../ui/data/UsualStrip.tsx';
import { usePhone } from '../../ui/lib/phone.ts';
import { skylineOf } from '../../ui/lib/skyline.ts';
import { Explored, Inside, Onward, type Wire } from './Explored.tsx';
import type { TabProps } from './tab.ts';
import { useKept } from './useKept.ts';
import { useRead } from './useRead.ts';
import { useSteady } from './useSteady.ts';

const drawing = (code: string | null) => (code === null ? null : skylineOf(code).replace('sky-', ''));
const never = () => new Promise<never>(() => {});
/** A choice on the flight that is shown: the next one begins with none. */
function useOwn(name: string, id: string): [string | null, (next: string | null) => void] {
  const [kept, keep] = useKept<string | null>(name, null), at = `${id} `;
  return [kept?.startsWith(at) ? kept.slice(at.length) : null, (next) => keep(next === null ? null : at + next)];
}

interface HeroProps extends Pick<TabProps, 'down' | 'lost' | 'flightPage' | 'moments'> {
  id: string;
  /** The flight with one of its values pressed, or with none. Null: it is still to be read, and `children` say so. */
  of: (pressed: MeasureId | null) => LastFlight | null;
  /** What it was worked out from. */
  from: { account: Account; usual: UsualOfFlight } | null;
  /** The page of the flight, where it is read already. */
  page?: FlightPage;
  /** Read again when it changes. */
  newest: string;
  head: string;
  /** Begins the names of its values and presses. */
  wire: Wire;
  headId: string;
  /** Its heading takes the focus on a page of its own. */
  own?: true;
  children: ReactNode;
}
export function Hero({ id, of, from, page, newest, head, wire, headId, own, down, lost, flightPage, moments, children }: HeroProps) {
  const [value, setValue] = useOwn('last.value', id), [picked, setPart] = useOwn('last.part', id), [moved, move] = useOwn('last.at', id), phone = usePhone();
  const place = useRef<HTMLElement>(null), hold = useSteady(place), last = of(value as MeasureId | null), slip = last?.slip, base = slip?.base, end = slip?.end ?? null, times = slip && [...slip.moments.map((m) => m.flown), ...slip.fields.map((f) => f.feet)].join();
  const part = slip && picked !== null && (picked === 'stand' ? slip.parts.stand : picked in slip.parts) ? picked as Part : null;
  // The larger answer, asked for once there is a drawing for it.
  const drawn = !!slip, { told, failed, again } = useRead(useCallback(() => (drawn ? moments(id) : never()), [drawn, moments, id]), newest);
  const places = useMemo(() => (told && slip ? placesOf(told, slip) : []), [told, base, end, times]), stream = useMemo(() => (told && slip ? streamOf(told, slip) : null), [told, base, end, times]);
  // Kept as the part that was pressed, or as a minute.
  const standsAt = (flight: LastFlight | null, to: string | null) => (flight?.slip ? standing(flight.slip, places, to === null ? flight.stands : to in flight.slip.parts ? to as Part : Number(to)) : { now: -1, place: null });
  const { now: at, place: here } = standsAt(last, moved), row = places[at], now = told && row && nowOf(told, row, base!);
  // An opened part closes when the aircraft leaves it.
  const go = (to: string | null, flight = last) => { move(to); if (standsAt(flight, to).place?.part !== part) setPart(null); };
  const explored = last?.chosen?.last && <Explored chosen={last.chosen} wire={wire} id={id} down={down} />;
  // Its own press is gone then: the keyboard goes on at the row that was chosen.
  const back = () => { setValue(null); go(null, of(null)); place.current?.querySelector<HTMLElement>('.wl-usual-strip[aria-pressed="true"]')?.focus(); };
  return (
    <section className="wl-page-logbook__all wl-page-insights__last" aria-labelledby={headId} ref={place} onClick={hold}>
      <div className="wl-page-insights__landing">
        <h2 className="wl-page-logbook__quiet" id={headId} tabIndex={own && -1} data-v={`${wire}.head`}>{head}</h2>
        {last && <LeadValue key={last.chosen?.id} wraps wire={last.lead.landing ? 'ins.g' : `${wire}.lead`} figure={last.lead.figure} unit={last.lead.unit} sign={last.lead.sign} state={last.lead.sign ? 'sign' : 'ok'} />}
        {last?.say && <div data-v={`${wire}.say`}><Sentence>{last.say}</Sentence></div>}
        {!phone && explored}
        {children}
        {last?.chosen && <Onward chosen={last.chosen} wire={wire} different={of(null)!.lead.landing === false && !!from?.usual.stoodOut} back={back} down={down} />}
      </div>
      {last?.strip && (
        <div className="wl-page-insights__usual" data-v={`${wire}.usual`}>
          <UsualStrip {...stripWords} {...last.strip} pick={{ value: last.chosen?.id ?? null, press: `${wire}.value`, label: stripWords.label, onPick: (one) => { setValue(one); go(null, of(one as MeasureId)); } }} under={phone && explored} />
        </div>
      )}
      {last && (
        <div className="wl-page-insights__wide" data-v={`${wire}.profile`}>
          {slip ? (
            <EveningSlip {...slipWords} {...slip} stream={stream ?? undefined} cities={{ from: drawing(last.ends.from), to: drawing(last.ends.to) }} value={part} here={here?.part ?? null} press={`${wire}.part`}
              onPick={(one) => { const close = one === part; setPart(close ? null : one); if (!close && spanOf(slip.moments, one)) move(one); }}
              aircraft={here?.at ?? null} high={row ? row.over : here?.ground ? 0 : undefined} moves={now ? { at: places.map((p) => p.at), now: at, name: minuteWords.control, words: now.words, press: `${wire}.move`, onPick: (to) => go(`${to}`) } : undefined}
              now={{ wire: `${wire}.now`, wind: now?.wind ?? null, values: now ? now.values : here ? [timeAt(base!, here.at)] : [], ground: here?.ground === true, children: (
                <>
                  {now?.says.map((text) => <p className="wl-page-logbook__quiet" key={text}>{text}</p>)}
                  {!told && !failed && <Sentence tone="working" icon="logbook" work={!lost}>{minuteWords.reading}</Sentence>}
                  {failed && (
                    <div className="wl-page-logbook__group">
                      <Sentence tone="failed" icon="failed" second={failed}>{minuteWords.unread}</Sentence>
                      <div><Button kind="quiet" press={`${wire}.move.again`} disabled={lost} onPress={again}>{minuteWords.again}</Button></div>
                    </div>
                  )}
                </>
              ) }}>
              <Inside part={part} wire={wire} id={id} of={from!} page={page} newest={newest} flightPage={flightPage} lost={lost} key={id} />
            </EveningSlip>
          ) : <p>{last.noSlip}</p>}
          {slip && [...slip.notes, ...stream?.notes ?? []].map((n) => <p className="wl-page-logbook__quiet" key={n}>{n}</p>)}
        </div>
      )}
      {last && last.notes.length > 0 && <div className="wl-page-insights__wide wl-page-insights__notes" data-v={`${wire}.notes`}>{last.notes.map((n) => <p key={n.kind}><b>{n.name}</b> {n.text}</p>)}</div>}
    </section>
  );
}
