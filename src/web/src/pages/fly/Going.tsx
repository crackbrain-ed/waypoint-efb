// Whether the flight goes back or lands elsewhere: the answers beside the question, the same said unasked under "More", and the way back.
import { useLayoutEffect, useRef, useState, useSyncExternalStore, type ReactNode } from 'react';
import { airportNames, lookUpAirport } from '../../airports.ts';
import { notFound } from '../../stage/form.ts';
import type { GoingMore, GoingQuestion } from '../../stage/going.ts';
import type { StageSentence } from '../../stage/sentence.ts';
import { Button } from '../../ui/base/Button.tsx';
import { MoreList } from '../../ui/base/MoreList.tsx';
import { SelectBox } from '../../ui/form/SelectBox.tsx';
import { WhereTo } from '../../ui/form/WhereTo.tsx';
import type { Actions } from '../../wire/actions.ts';
import { placeLine } from '../../wire/placeName.ts';
import type { ArgsOf } from '../../wire/presses/index.ts';
import { drawSentence } from '../stageParts.tsx';
import { GUARD_MS } from './useAsked.ts';

const OTHER = 'Other airport';
const LIST = { close: 'Close', reading: 'Reading the list.', none: 'Nothing fits.', most: 'Type to find more.', count: (rows: number) => (rows === 1 ? '1 row' : `${rows} rows`) };
type Said = ArgsOf<'going.other'>[0];

/** Every airport, found by its name or code. */
function Airports({ actions, disabled, onPick }: { actions: Actions; disabled: boolean; onPick: (airport: string) => void }) {
  const find = async (typed: string) => {
    const out = await actions.press('fly.airports.find', { typed });
    if (out.end !== 'done') throw new Error(out.end);
    return out.answer.map((a) => { airportNames.put(a); return { id: a.icao, text: a.icao, second: placeLine(a) ?? undefined }; });
  };
  return <SelectBox label={OTHER} placeholder="Choose" options={[]} words={LIST} empty="Type the airport." press="going.say" disabled={disabled} onPick={onPick} search={{ hint: 'Airport', onSearch: find, failed: 'The airports were not read.', press: 'fly.airports.find' }} />;
}

/** No list stands beside this question. On a phone the first line is all there is room for: the field with the letters is right over it. */
export const unknownHere = (code: string, none: boolean): StageSentence => ({ ...notFound(code, none), second: 'Type its four letters again.', ends: true });

/** Any airport by its four letters, or one of those beside the field. */
function Where({ where, disabled, actions, onUnknown }: { where: NonNullable<GoingQuestion['where']>; disabled: boolean; actions: Actions; onUnknown: (said: StageSentence | null) => void }) {
  const [typed, setTyped] = useState(''), newest = useRef(typed), shown = useRef(where), over = useRef(false), since = useRef(0), box = useRef<HTMLDivElement>(null);
  // None changes under a finger, the mouse or the keys: those that stand there are the ones pressed.
  if (!over.current && !(document.activeElement?.localName === 'button' && box.current?.contains(document.activeElement))) shown.current = where;
  const { codes, names, label } = shown.current, type = (text: string) => { newest.current = text; setTyped(text); onUnknown(null); };
  // A click that was on its way when others came is not for them.
  useLayoutEffect(() => { since.current = Date.now(); }, [codes.join()]);
  const say = async (code: string, offered: boolean) => {
    type(offered ? '' : code);
    if (offered) return void actions.press('going.yes', { ...where.args as Said, airport: code });
    const found = await lookUpAirport(code).catch(() => undefined);
    // Typed anew meanwhile, or the question is over.
    if (newest.current !== code || !box.current) return;
    if (found) void actions.press('going.other', { ...where.args as Said, airport: code });
    else onUnknown(unknownHere(code, found === null));
  };
  return (
    <div ref={box} onClickCapture={(e) => { if (e.detail > 0 && Date.now() - since.current < GUARD_MS) e.stopPropagation(); }} onPointerEnter={() => { over.current = true; }} onPointerDown={() => { over.current = true; }} onPointerLeave={() => { over.current = false; }} onPointerCancel={() => { over.current = false; }}>
      <WhereTo small hint="where?" label="Where to" press="going.other" value={typed} disabled={disabled} onCode={(code, offered) => void say(code, offered)} onChange={type} ideas={{ label, codes, press: 'going.yes', name: (code) => names[codes.indexOf(code)] }} />
    </div>
  );
}

/** The sentence with its answers beside it. A press answers the question it was drawn with, whatever has come since. */
export function Answered({ going, lost, phone, refused, actions, children }: { going: GoingQuestion; lost: boolean; phone: boolean; refused: boolean; actions: Actions; children: ReactNode }) {
  const running = useSyncExternalStore(actions.subscribe, actions.running).map((r) => r.id), sent = running.some((id) => id.startsWith('going.')), [unknown, setUnknown] = useState<StageSentence | null>(null);
  return (<>
    <div className="wl-page-fly__ask" data-ask="going" data-many={!!going.where || refused || undefined}>
      <div>{children}</div>
      <div className="wl-page-fly__answers" role="group" aria-label={going.words}>
        {going.where && <Where where={going.where} disabled={lost || sent} actions={actions} onUnknown={setUnknown} />}
        {going.presses.map((b) => <Button key={b.press} kind="quiet" press={b.press} disabled={lost || sent} busy={running.includes(b.press)} onPress={() => void actions.press(b.press, b.args as Said)}>{b.label}</Button>)}
      </div>
    </div>
    {unknown && !refused && <div className="wl-page-fly__no">{drawSentence(unknown, lost, phone)}</div>}
  </>);
}

/** What "More" or the sign in the head opens: what was said and by whom it was seen, another airport, and the way back to the booked one. */
export function GoingPanel({ going: { flight, now, from, booked, to, air, rows }, lost, actions }: { going: GoingMore; lost: boolean; actions: Actions }) {
  const [refused, setRefused] = useState<string>(), sent = useSyncExternalStore(actions.subscribe, actions.running).some((r) => r.id.startsWith('going.')) || lost;
  const say = async (press: 'going.say' | 'going.undo', airport: string) => {
    setRefused(undefined);
    const went = await actions.press(press, { flight, airport, at: null, now });
    if (went.end === 'refused') setRefused([went.says, went.fix].filter(Boolean).join(' '));
  };
  return (
    <>
      {rows.length > 0 && <MoreList rows={rows} />}
      {air && <div className="wl-page-around__sure">
        {to !== from && <Button kind="quiet" press="going.say" disabled={sent} onPress={() => void say('going.say', from)}>{`Go back to ${from}`}</Button>}
        {to && <Button kind="quiet" press="going.undo" disabled={sent} onPress={() => void say('going.undo', to)}>{`Go on to ${booked}`}</Button>}
        <Airports actions={actions} disabled={sent} onPick={(airport) => void say('going.say', airport)} />
        <p role="status">{refused}</p>
      </div>}
    </>
  );
}
