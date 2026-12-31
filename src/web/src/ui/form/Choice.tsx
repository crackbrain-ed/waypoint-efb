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
  /** Its label is drawn in its frame, as in the boxes it stands beside. Two options only. */
  boxed?: boolean;
  /** Drawn small beside a name. */
  small?: boolean;
  /** Small and right under other presses: a finger has it downwards only, so they lose nothing. */
  under?: boolean;
  busy?: boolean;
  disabled?: boolean;
}

const MOST_LETTERS = 12;
/** Two or three side by side on a phone have room for so many letters each; a sign takes the room of three, and so does its check. */
const FITS = { 2: 15, 3: 10 };

type OptionsProps = Omit<ChoiceProps, 'options'> & { options: readonly Option[]; look: string };
function Options({ options, value, label, press, onPick, boxed = false, small = false, busy = false, disabled = false, look }: OptionsProps) {
  const name = useName(label), signs = options.some((o) => o.icon);
  const entry = options.find((o) => o.id === value && !o.disabled) ?? options.find((o) => !o.disabled);
  return (
    <div className={look} role="radiogroup" {...name} aria-busy={busy || undefined} aria-disabled={disabled || undefined}
      onKeyDown={(e) => { if (!busy) along(e, '[role="radio"]')?.click(); }}>
      {boxed && <span className="wl-choice__label" data-align="label" aria-hidden="true">{label}</span>}
      {options.map((o) => {
        const chosen = o.id === value, words = <>
          {busy && chosen && !small ? <WorkingRing icon={o.icon ?? 'hourglass'} work /> : o.icon && <Icon name={o.icon} size={18} />}
          {o.text}
          {signs && chosen && <Icon name="check" size={18} />}
        </>;
        return (
          <button type="button" className="wl-choice__option" role="radio" key={o.id} value={o.id} aria-checked={chosen} tabIndex={o === entry ? 0 : -1}
            data-press={press} disabled={disabled || o.disabled} onClick={() => { if (!busy && !chosen) onPick(o.id); }}>
            {boxed ? <span className="wl-choice__plate">{words}</span> : words}
          </button>
        );
      })}
    </div>
  );
}

/** Every option is seen before the press. A press or an arrow takes the option it is on, never "the next one". */
export function Choice({ options, value, label, press, onPick, boxed = false, small = false, under = false, busy = false, disabled = false }: ChoiceProps) {
  if (options.length < 2 || options.length > 3) throw new RangeError(`choice-of-${options.length}`);
  const long = options.find((o) => [...o.text].length > MOST_LETTERS);
  if (long) throw new RangeError(`choice-too-long-${long.id}`);
  const look = ['wl-choice', small ? 'wl-choice--small' : 'wl-choice--wide', boxed && 'wl-choice--box', under && 'wl-choice--under', !small && options.some((o) => o.text.length + (o.icon ? 6 : 0) > FITS[options.length]) && 'wl-choice--stack'].filter(Boolean).join(' ');
  return <Options {...{ options, value, label, press, onPick, boxed, small, busy, disabled, look }} />;
}

/** All in one line, also more and longer ones: `LineOrBox` draws it where the line has room. */
export const ChoiceLine = (props: Pick<ChoiceProps, 'value' | 'label' | 'press' | 'onPick'> & { options: readonly Option[] }) => <Options {...props} look="wl-choice wl-choice--line" />;
