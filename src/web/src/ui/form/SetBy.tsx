import { Fragment } from 'react';
import { Button } from '../base/Button.tsx';

export interface SetByProps {
  /** Who set it: "Set by Example Air:". */
  by: string;
  /** What is set, as text only: { word: 'alternate', value: 'XEXC' }. With none, only the link stands there. */
  facts: readonly { word?: string; value: string; wire?: string }[];
  /** The words of the link to the events, where there is one. */
  events?: string;
  press?: string;
  onEvents?: () => void;
  /** The link is there and can't be pressed now. */
  disabled?: boolean;
}

/** What the airline has set for the flight. Nothing of it can be changed here, so nothing of it looks like a control. */
export function SetBy({ by, facts, events, press, onEvents, disabled }: SetByProps) {
  return (
    <div className="wl-set-by" data-align="note">
      {facts.length > 0 && (
        <p>
          {by}{' '}
          <b className="wl-set-by__facts">
            {facts.map(({ word, value, wire }, at) => <Fragment key={at}>{at > 0 && ', '}{word && `${word} `}<span data-v={wire}>{value}</span></Fragment>)}
          </b>
        </p>
      )}
      {events && press && onEvents && <span className="wl-set-by__link"><Button kind="link" press={press} disabled={disabled} onPress={onEvents}>{events}</Button></span>}
    </div>
  );
}
