import { Icon } from '../base/Icon.tsx';
import { WorkingRing } from '../base/WorkingRing.tsx';
import { along } from '../lib/arrows.ts';
import { useName } from './rowName.ts';

export interface Option { id: string; text: string; icon?: string; disabled?: boolean }

export interface ChoiceProps {
  /** Two or three, of at most 12 letters each. More, or longer ones, are a SelectBox. */
  options: readonly [Option, Option] | readonly [Option, Option, Option];
  /** The id of the chosen one. None is marked when it is none of them. */
  value: string | null;
  /** Not needed in a Row: the choice has the row's. */
  label?: string;
  press: string;
  onPick: (id: string) => void;
  /** Drawn small beside a name. */
  small?: boolean;
  busy?: boolean;
  disabled?: boolean;
}

const MOST_LETTERS = 12;
/** Three words side by side fit on a phone up to so many letters; a sign takes the room of three. */
const FITS = 18;

/** Every option is seen before the press. A press or an arrow takes the option it is on, never "the next one". */
export function Choice({ options, value, label, press, onPick, small = false, busy = false, disabled = false }: ChoiceProps) {
  if (options.length < 2 || options.length > 3) throw new RangeError(`choice-of-${options.length}`);
  const long = options.find((o) => [...o.text].length > MOST_LETTERS);
  if (long) throw new RangeError(`choice-too-long-${long.id}`);
  const name = useName(label), signs = options.some((o) => o.icon);
  const room = options.reduce((sum, o) => sum + o.text.length + (o.icon ? 3 : 0), signs ? 3 : 0);
  const look = ['wl-choice', small ? 'wl-choice--small' : 'wl-choice--wide', !small && options.length > 2 && room > FITS && 'wl-choice--stack'].filter(Boolean).join(' ');
  const entry = options.find((o) => o.id === value && !o.disabled) ?? options.find((o) => !o.disabled);
  return (
    <div className={look} role="radiogroup" {...name} aria-busy={busy || undefined} aria-disabled={disabled || undefined}
      onKeyDown={(e) => { if (!busy) along(e, '[role="radio"]')?.click(); }}>
      {options.map((o) => {
        const chosen = o.id === value;
        return (
          <button type="button" className="wl-choice__option" role="radio" key={o.id} value={o.id} aria-checked={chosen} tabIndex={o === entry ? 0 : -1}
            data-press={press} disabled={disabled || o.disabled} onClick={() => { if (!busy && !chosen) onPick(o.id); }}>
            {busy && chosen && !small ? <WorkingRing icon={o.icon ?? 'hourglass'} work /> : o.icon && <Icon name={o.icon} size={18} />}
            {o.text}
            {signs && chosen && <Icon name="check" size={18} />}
          </button>
        );
      })}
    </div>
  );
}
