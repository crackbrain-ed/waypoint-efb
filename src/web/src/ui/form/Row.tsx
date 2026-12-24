import { useId, type ReactNode } from 'react';
import { RowName } from './rowName.ts';

export interface RowProps {
  label: string;
  /** One control. It takes the row's label and the sentences under it, and needs no label of its own. */
  children?: ReactNode;
  note?: string;
  /** What a change brings with it. It always stands there. */
  consequence?: string;
  /** Why the last change was refused: said when it comes. */
  says?: string;
  /** The sign of an app or a service, before the label. */
  sign?: ReactNode;
  /** A word beside the label, as "Not found". */
  state?: string;
  tone?: 'caution';
  version?: string;
  /** On a phone the control stands under the label: for a Choice, a Slider or a TextField. */
  wide?: boolean;
}

/** A label and one control, in a list. */
export function Row({ label, children, note, consequence, says, sign, state, tone, version, wide = false }: RowProps) {
  const id = useId(), notes = [[note, 'note'], [consequence, 'consequence'], [says, 'says']].filter(([text]) => text).map(([, end]) => id + end).join(' ');
  return (
    <li className={['wl-row', sign && 'wl-row--sign', wide && 'wl-row--stack'].filter(Boolean).join(' ')}>
      {sign}
      <span className="wl-row__text">
        <span className="wl-row__name" id={id}>{label}</span>
        {state && <span className="wl-row__state" data-tone={tone}>{state}</span>}
        {note && <span className="wl-row__note" id={`${id}note`}>{note}</span>}
        {consequence && <span className="wl-row__note" id={`${id}consequence`}>{consequence}</span>}
        <span className="wl-row__note" id={`${id}says`} role="status" data-tone="caution">{says}</span>
      </span>
      {(sign || version) && <span className="wl-row__version">{version}</span>}
      <RowName value={{ label: id, notes }}>{children}</RowName>
    </li>
  );
}
