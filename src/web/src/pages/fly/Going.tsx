// Whether the flight goes back or lands elsewhere: the answers beside the question, the same said unasked under "More", and the way back.
import { useState, useSyncExternalStore, type ReactNode } from 'react';
import { airportNames } from '../../airports.ts';
import type { GoingMore, GoingQuestion } from '../../stage/going.ts';
import { Button } from '../../ui/base/Button.tsx';
import { MoreList } from '../../ui/base/MoreList.tsx';
import { SelectBox } from '../../ui/form/SelectBox.tsx';
import type { Actions } from '../../wire/actions.ts';
import { placeLine } from '../../wire/placeName.ts';
import type { ArgsOf } from '../../wire/presses/index.ts';

const OTHER = 'Other airport';
const LIST = { close: 'Close', reading: 'Reading the list.', none: 'Nothing fits.', most: 'Type to find more.', count: (rows: number) => (rows === 1 ? '1 row' : `${rows} rows`) };
type Said = ArgsOf<'going.other'>[0];

/** Every airport, found by its name or code. `bare`: a button among the answers. */
function Airports({ actions, press, disabled, bare, onPick }: { actions: Actions; press: 'going.other' | 'going.say'; disabled: boolean; bare?: true; onPick: (airport: string) => void }) {
  const find = async (typed: string) => {
    const out = await actions.press('fly.airports.find', { typed });
    if (out.end !== 'done') throw new Error(out.end);
    return out.answer.map((a) => { airportNames.put(a); return { id: a.icao, text: a.icao, second: placeLine(a) ?? undefined }; });
  };
  return <SelectBox label={OTHER} placeholder={bare ? OTHER : 'Choose'} bare={bare} options={[]} words={LIST} empty="Type the airport." press={press} disabled={disabled} onPick={onPick} search={{ hint: 'Airport', onSearch: find, failed: 'The airports were not read.', press: 'fly.airports.find' }} />;
}

/** The sentence with its answers beside it. A press answers the question it was drawn with, whatever has come since. */
export function Answered({ going, lost, refused, actions, children }: { going: GoingQuestion; lost: boolean; refused: boolean; actions: Actions; children: ReactNode }) {
  const running = useSyncExternalStore(actions.subscribe, actions.running).map((r) => r.id), sent = running.some((id) => id.startsWith('going.'));
  return (
    <div className="wl-page-fly__ask" data-ask="going" data-many={going.presses.length > 2 || refused || undefined}>
      <div>{children}</div>
      <div className="wl-page-fly__answers" role="group" aria-label={going.words}>
        {going.presses.map((b) => (b.press === 'going.other'
          ? <Airports key={b.press} actions={actions} press={b.press} disabled={lost || sent} bare onPick={(airport) => void actions.press('going.other', { ...b.args as Said, airport })} />
          : <Button key={b.press} kind="quiet" press={b.press} disabled={lost || sent} busy={running.includes(b.press)} onPress={() => void actions.press(b.press, b.args as Said)}>{b.label}</Button>))}
      </div>
    </div>
  );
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
        <Airports actions={actions} press="going.say" disabled={sent} onPick={(airport) => void say('going.say', airport)} />
        <p role="status">{refused}</p>
      </div>}
    </>
  );
}
