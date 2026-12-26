import { createContext, useContext, useId, type ReactNode } from 'react';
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
  /** After the label, as the version of an app on this PC. */
  detail?: ReactNode;
  /** A word beside the label, as "Not found". */
  state?: string;
  tone?: 'caution';
  /** Presses beside the label that lead on from it, as "Not set up". */
  leads?: ReactNode;
  version?: ReactNode;
  /** The label can take the focus under this id, for a press elsewhere that leads to this row. */
  at?: string;
  /** Its own rows, while it is open. */
  under?: ReactNode;
  /** The id of its value in the wiring. */
  wire?: string;
  /** On a phone the control stands under the label: for a Choice, a Slider or a TextField. */
  wide?: boolean;
}

/** The rows stand beside a list of sections: they are narrow already on an upright tablet. */
export const BesideList = createContext(false);

/** A label and one control, in a list. */
export function Row({ label, children, note, consequence, says, sign, detail, state, tone, leads, version, at, under, wire, wide = false }: RowProps) {
  const own = useId(), id = at ?? own, notes = [[note, 'note'], [consequence, 'consequence'], [says, 'says']].filter(([text]) => text).map(([, end]) => id + end).join(' ');
  return (
    <li className={['wl-row', sign && 'wl-row--sign', wide && 'wl-row--stack', useContext(BesideList) && 'wl-row--narrow'].filter(Boolean).join(' ')} data-v={wire}>
      {sign}
      <span className="wl-row__text">
        <span className="wl-row__name" id={id} tabIndex={at ? -1 : undefined}>{label}</span>
        {detail && <span className="wl-row__detail">{detail}</span>}
        {state && <span className="wl-row__state" data-tone={tone}>{state}</span>}
        {leads && <span className="wl-row__leads">{leads}</span>}
        {note && <span className="wl-row__note" id={`${id}note`}>{note}</span>}
        {consequence && <span className="wl-row__note" id={`${id}consequence`}>{consequence}</span>}
        <span className="wl-row__note" id={`${id}says`} role="status" data-tone="caution">{says}</span>
      </span>
      {(sign || version) && <span className="wl-row__version">{version}</span>}
      <RowName value={{ label: id, notes }}>{children}</RowName>
      {under && <ul className="wl-row__under">{under}</ul>}
    </li>
  );
}
