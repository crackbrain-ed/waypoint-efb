import { airlineName, airlineSays } from '../flyModel.ts';
import type { AirlineIdentity } from '../state.ts';
import { AirlinePicker, SWITCH_NOTE } from './AirlinePicker.tsx';

/** The airline the pilot flies for, under the field of its site: a choice where the account has several, else its name. */
export function AirlineLines({ airline, choose, switchTo, busy }: {
  airline: AirlineIdentity | null; busy: boolean;
  /** Opens the window to choose it there. */
  choose: () => void; switchTo?: (id: string, name: string) => void;
}) {
  const says = airlineSays(airline);
  return (
    <>
      {says.list && switchTo ? (
        <div className="wp-field">
          <span className="wp-field__label" id="airline-pick-l">Airline</span>
          <div className="wp-field__row"><AirlinePicker id="airline-pick" labelId="airline-pick-l" identity={airline} busy={busy} pick={switchTo} bare /></div>
          <p className="wp-field__help" id="airline-pick-note">{SWITCH_NOTE}</p>
        </div>
      ) : <p className="wp-conn__quiet" id="airline-name">Airline: {airlineName(airline)}</p>}
      {says.words && (
        <div className="wp-conn__more" id="airline-says">
          <span role="status">{says.words}</span>
          {says.window && <button type="button" className="wp-button wp-button--sm" onClick={choose}>Open the window</button>}
        </div>
      )}
    </>
  );
}
