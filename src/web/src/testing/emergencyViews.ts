// An emergency, for the scenes and the tests: what the core says of the airports around, all invented.
import type { AtcMessage, Emergency, Snapshot } from '../state.ts';
import { load } from './snapshots.ts';

type Near = Emergency['nearest'][number];
export const near = (icao: string, nm: number, more: Partial<Near> = {}): Near => ({ icao, name: `${icao} Field`, nm, runway: '16/34', lengthFt: 10500, wind: null, ...more });
export function emergency(s: Snapshot, more: Partial<Emergency> = {}): Snapshot {
  const ago = (minutes: number) => new Date(Date.parse(s.now) - minutes * 60000).toISOString();
  s.flight!.emergency = { from: ago(1), by: 'pilot', nearest: [
    near('XEXA', 8.2, { wind: { fromDeg: 250, kt: 8, gustKt: null, at: ago(24) } }), near('XEXC', 21, { runway: null, lengthFt: null }), near('XEXD', 64, { wind: { fromDeg: null, kt: 3, gustKt: 14, at: ago(130) } }),
  ], ...more };
  s.flight!.quiet = true;
  return s;
}
const flying = () => load('vatsim-cruise');
export const emergencyViews = {
  near: (): [Snapshot, boolean] => [emergency(flying()), false], lost: (): [Snapshot, boolean] => [emergency(flying()), true],
  called: (): [Snapshot, boolean] => [emergency(calling(flying(), { kind: 'private' })), false],
  unread: (): [Snapshot, boolean] => { const s = emergency(flying()); s.flight!.emergency!.nearest.shift(); return [s, false]; },
  small: (): [Snapshot, boolean] => { const s = emergency(flying()); s.flight!.emergency!.nearest.unshift(near('XEXE', 4.1, { small: true, lengthFt: 2300 })); return [s, false]; },
  none: (): [Snapshot, boolean] => [emergency(flying(), { nearest: [], none: 'noneNear' }), false], noPlace: (): [Snapshot, boolean] => [emergency(flying(), { nearest: [], none: 'noPlace', by: 'network' }), false],
  taxi: (): [Snapshot, boolean] => [emergency(load('vatsim-taxi-out')), false],
};
export function calling(s: Snapshot, message: Partial<AtcMessage> = {}): Snapshot {
  s.flight!.messages = [{ n: 1, kind: 'radio', from: 'XEXC_CTR', frequency: '126.700', at: new Date(Date.parse(s.now) - 20000).toISOString(), text: 'XAMPLE1, contact me on 126.700 please.', ...message }];
  return s;
}
