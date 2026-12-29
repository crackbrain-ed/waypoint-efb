// The phone and the PIN: whether a phone may open wayPoint and at which address, the PIN it is asked for, and when the page locks. A PIN
// that is typed is in its field only: these rows are told whether there is one, never which.
import { findHelp, PIN } from '../findHelp.ts';
import { waitWords } from '../lockWords.ts';
import { tips } from '../tips.ts';
import { phone as readPhone, pin as readPin } from '../wire/select.ts';
import { PC_ONLY, pcRow, saidOnce, switchRow, unreadRow, type PinFields, type SettingRow, type Where } from './settings.ts';

export type PhoneView = Parameters<typeof readPhone.on>[0];
export type PinView = Parameters<typeof readPin.set>[0];
/** The fields that are open: one of them at a time. `phone`: the PIN that is set to turn the phone on. */
export type PinArea = 'phone' | 'set' | 'change' | 'remove';
export interface PhoneTold {
  phone: PhoneView | null;
  pin: PinView | null;
  /** Why the last reading of each failed. */
  why: { phone: string | null; pin: string | null };
  where: Where;
  area: PinArea | null;
  wrong: PinFields['wrong'];
  /** The seconds until a PIN may be tried again. */
  wait: number;
  /** Copying works in this browser, and what was copied last. */
  copies: boolean;
  copied: string | null;
  tips: boolean;
}

const ON = { key: 'phone-on', label: 'Open wayPoint on my phone or tablet' }, PIN_ROW = { key: 'pin', label: 'PIN' }, AFTER = { key: 'pin-after', label: 'Lock after' };
export const PIN_FIELDS = 'pin-fields';
const times: readonly (readonly [number, string])[] = [[1, '1 minute'], [5, '5 minutes'], [15, '15 minutes'], [30, '30 minutes'], [60, '1 hour'], [0, 'Never']];

const isPin = (typed: string) => /^[0-9]{4,8}$/.test(typed), BAD = 'Use 4 to 8 digits.';
/** Where the current PIN is typed; -1 where none is. */
export const currentAt = (area: PinArea): number => (area === 'change' || area === 'remove' ? 0 : -1);
function check(area: PinArea) {
  return (typed: readonly string[]) => {
    const from = currentAt(area) + 1, [pin, repeat] = typed.slice(from);
    if (from && !isPin(typed[0])) return { field: 0, text: BAD };
    if (area === 'remove') return null;
    return !isPin(pin) ? { field: from, text: BAD } : pin !== repeat ? { field: from + 1, text: 'The two PINs are different.' } : null;
  };
}

function fieldsOf(area: PinArea, { wrong, wait }: PhoneTold): SettingRow[] {
  const now = { id: 'current', label: 'Current PIN' }, fresh = [{ id: 'new', label: 'New PIN', help: '4 to 8 digits.' }, { id: 'repeat', label: 'Repeat the PIN' }], help = findHelp(PIN)!;
  const row: SettingRow = {
    key: PIN_FIELDS, label: '', pins: {
      press: area === 'remove' ? 'set.pin.remove' : 'set.pin.set', fields: area === 'remove' ? [now] : area === 'change' ? [now, ...fresh] : fresh,
      text: area === 'phone' ? 'Save and switch on' : area === 'remove' ? 'Remove PIN' : 'Save', keys: { label: 'Keys for the PIN', clear: 'Clear', back: 'Delete' },
      check: check(area), wrong, waits: wait > 0 ? waitWords(wait) : undefined,
    },
  };
  // Where the current PIN is typed, the way on without it.
  const says = area === 'set' ? [...help.steps, help.cant].join(' ') : area === 'phone' ? null : help.cant;
  return says ? [row, { key: 'pin-help', label: '', text: says }] : [row];
}

const opener = (area: PinArea, text: string, name: string, now: PinArea | null) => ({ press: 'set.pin.open', args: { area }, text: now === area ? 'Close' : text, name: now === area ? `Close: ${name}` : name, opens: now === area });

function phoneRows(told: PhoneTold): SettingRow[] {
  const { phone, why, where, area, copies, copied } = told;
  if (!phone) return [unreadRow(ON.key, ON.label, why.phone, 'set.phone.read')];
  const pc = where === 'pc', on = readPhone.on(phone), chosen = readPhone.address(phone), noPin = !phone.pinSet, note = told.tips ? tips.tablet : undefined;
  const stopped = on && !phone.listening && phone.problem, gone = on && chosen !== null && !phone.addresses.some((a) => a.address === chosen);
  const copy = (what: string, text: string, name: string) => (copies ? { control: { kind: 'button', press: 'set.copy', args: { text, what }, text: copied === what ? 'Copied' : 'Copy', name } as const } : {});
  const first: SettingRow = {
    ...switchRow({ ...ON, note, on, press: 'set.phone.on', mayPress: pc }),
    ...(pc && noPin && !on && { still: true }),
    ...(pc && noPin && { more: 'Phones and tablets need a PIN first.', links: [opener('phone', 'Set a PIN', 'Set a PIN', area)], ...(area === 'phone' && { under: fieldsOf('phone', told) }) }),
    ...(on && !phone.url && !stopped && { more: `wayPoint found no address for your phone. ${pc ? 'Connect this PC to your network' : 'On the PC, connect to your network'}, then switch this off and on again.` }),
    ...(stopped && { more: [phone.problem!.message, phone.problem!.fix, !pc && phone.problem!.fix && 'Do that on the PC.'].filter(Boolean).join(' ') }),
  };
  if (!phone.url) return [first];
  const rows: SettingRow[] = [first, {
    // On a phone it is open already: its address is for another one, and its own camera can't read the code.
    key: 'phone-address', label: pc ? 'Open this on the phone' : 'Open this on another phone or tablet', note: phone.url, ...(gone && { more: "This address is no longer this PC's. Choose another." }), ...copy('address', phone.url, 'Copy the address'),
    ...(pc && { under: [{ key: 'phone-code', label: '', code: { text: phone.url, label: `The address as a code for the phone's camera: ${phone.url}` } }] }),
  }];
  if (pc && (gone || phone.addresses.length > 1)) rows.push({
    key: 'phone-pick', label: 'Address', wide: true, control: {
      kind: 'box', press: 'set.phone.on', args: {}, value: chosen, hint: 'Choose an address', explain: 'The address your phone opens wayPoint at.',
      options: phone.addresses.map((a) => ({ id: a.address, text: `${a.name}: ${a.address}` })), close: 'Close', none: 'No address',
    },
  });
  if (phone.firewall && phone.firewall !== 'open' && phone.fix) rows.push({
    key: 'phone-firewall', label: 'Windows Firewall',
    note: phone.firewall === 'likely-blocked' ? 'Windows Firewall likely stops phones. In an administrator terminal, run:'
      : "wayPoint doesn't know if Windows Firewall lets phones in. If the phone can't open the address, run this in an administrator terminal:",
    ...copy('command', phone.fix, 'Copy the command'),
    under: [{ key: 'phone-command', label: '', text: phone.fix }, { key: 'phone-private', label: '', text: 'If Windows has this Wi-Fi as a public network, set it to private too.' }],
  });
  if (pc) rows.push({ key: 'phone-devices', label: 'Signed-in phones and tablets', state: String(phone.devices), still: phone.devices === 0, control: { kind: 'button', press: 'set.phone.signOut', args: {}, text: 'Sign out all' } });
  return rows;
}

function pinRows(told: PhoneTold): SettingRow[] {
  const { pin, why, where, area } = told;
  if (!pin) return [unreadRow(PIN_ROW.key, PIN_ROW.label, why.pin, 'set.pin.read')];
  const on = readPin.set(pin), after = readPin.lockAfter(pin), pc = where === 'pc', open = area === 'phone' ? null : area, words = times.find(([m]) => m === after)?.[1] ?? `${after} minutes`;
  // While the PIN is typed in the row above, this row does not offer the same once more. Closed there, it is back.
  const sets = !(area === 'phone' && !on);
  const row: SettingRow = {
    ...PIN_ROW, state: on ? 'On' : 'Off', note: told.tips ? tips.pin : undefined, ...(!pc && { elsewhere: PC_ONLY }),
    ...(pc && sets && { control: { kind: 'button', ...(on ? opener('change', 'Change', 'Change: PIN', open) : opener('set', 'Set', 'Set: PIN', open)) } }), ...(pc && on && { links: [opener('remove', 'Remove', 'Remove: PIN', open)] }),
    ...(pc && open && { under: fieldsOf(open, told) }),
  };
  if (!on) return [row];
  if (!pc) return [row, { ...AFTER, state: words, elsewhere: PC_ONLY }];
  const options = (times.some(([m]) => m === after) ? times : [...times, [after, words] as const]).map(([m, text]) => ({ id: String(m), text }));
  return [row, { ...AFTER, wide: true, control: { kind: 'box', press: 'set.pin.lockAfter', args: {}, value: String(after), hint: words, explain: 'After this long without a press wayPoint asks for the PIN again.', options, close: 'Close', none: 'No time' } }];
}

export function phoneAndPin(told: PhoneTold): SettingRow[] {
  if (told.where === 'tablet') return saidOnce([pcRow(ON.key, ON.label), pcRow(PIN_ROW.key, 'PIN, and when wayPoint locks'), pcRow('tablet-app', "In the sim's tablet")]);
  return saidOnce([...phoneRows(told), ...pinRows(told)]);
}
