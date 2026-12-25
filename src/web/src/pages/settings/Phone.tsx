// Phone and tablet: the address for a phone, the PIN, when the page locks, and the app for the tablet inside the sim. What a PIN field holds
// goes from the field into the press: it is in no state here.
import { useContext, useEffect, useRef, useState } from 'react';
import { LockContext } from '../../components/LockButton.tsx';
import { currentAt, phoneAndPin, PIN_FIELDS, type PinArea } from '../../stage/setPhone.ts';
import { tabletRows } from '../../stage/setTablet.ts';
import { RowGroup } from '../../ui/form/RowGroup.tsx';
import type { Outcome } from '../../wire/actions.ts';
import type { GroupProps } from './group.ts';
import { SetRows, whereOf } from './SetRows.tsx';
import { useAnswer } from './useAnswer.ts';

/** How often the page looks how the tablet's app stands: it changes by itself, when the sim is closed. */
const LOOK = 3000;

export function Phone(group: GroupProps) {
  const { held, page: { actions, lost } } = group, where = whereOf(group), { pinSet } = useContext(LockContext), send = actions.press;
  const may = where !== 'tablet' && !lost;
  const phone = useAnswer(may ? (turn) => send('set.phone.read', { turn }) : null, held.run), pin = useAnswer(may ? (turn) => send('set.pin.read', { turn }) : null, held.run);
  const tablet = useAnswer(where === 'pc' && !lost ? (turn) => send('set.tablet.read', { turn }) : null, held.run);
  const [area, setArea] = useState<PinArea | null>(null), [wrong, setWrong] = useState<{ field: number; text: string } | null>(null), [wait, setWait] = useState(0), [copied, setCopied] = useState<string | null>(null);
  const { read: readPhone } = phone, { read: readPin } = pin, { read: readTablet } = tablet;
  const show = (next: PinArea | null) => {
    setArea(next);
    setWrong(null);
  };
  const known = useRef(pinSet);
  // Also when the PIN is set or taken away from another screen: the open fields no longer fit, and what was typed is forgotten.
  useEffect(() => {
    if (known.current === pinSet) return;
    known.current = pinSet;
    show(null);
    readPhone();
    readPin();
  }, [pinSet, readPhone, readPin]);
  useEffect(() => {
    if (where !== 'pc') return;
    const id = window.setInterval(readTablet, LOOK);
    return () => window.clearInterval(id);
  }, [where, readTablet]);
  useEffect(() => {
    if (wait <= 0) return;
    const id = window.setTimeout(() => setWait((w) => Math.max(0, w - 1)), 1000);
    return () => window.clearTimeout(id);
  }, [wait]);

  const typed = async (at: PinArea, [first, second]: readonly string[]) => {
    const asks = currentAt(at) === 0, current = asks ? first : undefined;
    const going: Promise<Outcome<unknown>> = at === 'remove' ? send('set.pin.remove', { current: first }) : send('set.pin.set', { pin: asks ? second : first, current });
    // A refusal stands at its field, a wait is counted down: neither is said a second time.
    await held.run(PIN_FIELDS, going.then((out) => (out.end === 'refused' ? { end: 'locked' } : out)));
    const out = await going;
    if (out.end === 'refused') {
      if (out.waitSeconds > 0) setWait(out.waitSeconds);
      return setWrong(out.code === 'pin-wait' ? null : { field: out.code !== 'wrong-pin' && at === 'change' ? 1 : 0, text: out.says });
    }
    if (out.end !== 'done') return;
    show(null);
    pin.read();
    if (at === 'phone') await phone.change('phone-on', () => send('set.phone.on', { on: true })); else phone.read();
  };
  const press = (key: string, id: string, args: Record<string, unknown>, value?: unknown) => {
    switch (id) {
      case 'set.phone.read': return phone.read();
      case 'set.pin.read': return pin.read();
      case 'set.tablet.read': return tablet.read();
      case 'set.phone.on': return void phone.change(key, () => send('set.phone.on', typeof value === 'string' ? { on: true, address: value } : { on: value === true }));
      case 'set.phone.signOut': return void phone.change(key, () => send('set.phone.signOut'));
      case 'set.pin.open': return show(area === args.area ? null : args.area as PinArea);
      case 'set.pin.lockAfter': return void pin.change(key, () => send('set.pin.lockAfter', { minutes: Number(value) }));
      case 'set.copy': return void navigator.clipboard.writeText(args.text as string).then(() => setCopied(args.what as string), () => setCopied(null));
      case 'set.tablet.add': case 'set.tablet.remove': case 'set.tablet.folder': return void tablet.change(key, () => send(id));
    }
  };
  const rows = phoneAndPin({
    phone: phone.view, pin: pin.view, why: { phone: phone.why, pin: pin.why }, where, area, wrong, wait, copied,
    copies: !!navigator.clipboard, tips: held.view?.wallpaper.showTips ?? true,
  });
  return (
    <div data-v="set.rows">
      <RowGroup title="Phone and tablet">
        <SetRows group={group} rows={where === 'pc' ? [...rows, ...tabletRows(tablet.view, tablet.why)] : rows} onPress={press} onPins={(_, __, given) => void (area && typed(area, given))} />
      </RowGroup>
    </div>
  );
}
