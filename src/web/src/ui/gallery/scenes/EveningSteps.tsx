import { EveningSteps, type EveningStep } from '../../data/EveningSteps.tsx';
import { State } from '../State.tsx';

const WORDS = { label: 'The steps of an evening', sign: 'the middle' }, NAMES = ["wayPoint's own steps", 'Waiting for an app', 'Services at the stand', 'Your own time', 'Not told apart'];
const steps = (minutes: (number | null)[], middles: (number | null)[], under?: string): EveningStep[] => {
  const most = Math.max(1, ...minutes.map((m) => m ?? 0), ...middles.map((m) => m ?? 0));
  return NAMES.map((name, i) => { const [m, middle] = [minutes[i], middles[i]]; return { id: `${i}`, name, ...(i === 2 && under && { under }), figure: m === null ? 'not known' : `${m} min`, ...(m !== null && { bar: m / most }), ...(m !== null && middle !== null && { beside: `, the middle ${middle}`, mark: middle / most }) }; });
};
const none = [null, null, null, null, null];
const VIEWS: Record<string, [name: string, rows: EveningStep[]][]> = {
  middles: [['with a middle, one at the end and one at the start', steps([6, 5, 31, 8, 14], [0, 7, 19, 8, 40], 'Boarding 18 min, fuel 9, catering 12. They overlap.')]],
  few: [['one step without a middle, and one that can\'t be told', steps([6, 11, null, 6, 0], [5, null, null, 7, 4], 'Not recorded before 1.0.16.')]],
  none: [['no middle yet', steps([2, 1, 0, 1, 1], none)]],
};
export const views = Object.keys(VIEWS), stillAlike = true;
export const kept: [number, number][] = [[1280, 800], [390, 844]];

export default function Scene({ view = 'middles' }: { view?: string }) {
  return <div style={{ maxWidth: 1160, padding: '8px 18px' }}>{VIEWS[view].map(([name, rows]) => <State name={name} key={name}><div style={{ width: '100%' }}><EveningSteps {...WORDS} rows={rows} note={rows.some((r) => r.mark !== undefined) ? 'The middle of the last 20 evenings before this one.' : null} /></div></State>)}</div>;
}

/** A mark stands at its own share of the scale, inside of its row. */
export function check(view = 'middles'): string[] {
  const wrong: string[] = [], rows = VIEWS[view].flatMap(([, all]) => all), drawn = [...document.querySelectorAll('.wl-evening-steps__row')];
  if (drawn.length !== rows.length) wrong.push(`${drawn.length} rows, not ${rows.length}`);
  drawn.forEach((row, i) => {
    const room = row.getBoundingClientRect(), scale = row.querySelector('.wl-evening-steps__scale')?.getBoundingClientRect(), mark = row.querySelector('.wl-evening-steps__mark')?.getBoundingClientRect(), { mark: at } = rows[i];
    if (Boolean(row.querySelector('.wl-evening-steps__bar')) !== (rows[i].bar ?? 0) > 0) wrong.push(`"${rows[i].name}": a bar too many or too few`);
    if (Boolean(mark) !== (at !== undefined)) wrong.push(`"${rows[i].name}": a mark too many or too few`);
    const bar = row.querySelector('.wl-evening-steps__bar')?.getBoundingClientRect();
    if (bar && scale && (Math.abs(bar.left - scale.left) > 0.5 || Math.abs(bar.width - rows[i].bar! * scale.width) > 0.5)) wrong.push(`"${rows[i].name}": its bar does not go from zero to its value`);
    if (mark && scale && Math.abs((mark.left + mark.right) / 2 - scale.left - at! * scale.width) > 1) wrong.push(`"${rows[i].name}": its mark is not at its value`);
    if (mark && (mark.left < room.left - 0.5 || mark.right > room.right + 0.5)) wrong.push('a mark stands outside of its row');
  });
  return wrong;
}
