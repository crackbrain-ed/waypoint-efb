import { Tag } from '../base/Tag.tsx';

/** How far it is and how long it takes, between the two airports before the flight. One of the two may be missing. */
export function Between({ nm, time, tag }: { nm?: string | null; time?: string | null; /** Beside the time: where it is from. */ tag?: string }) {
  if (!nm && !time) return null;
  return (
    <p className="wl-between">
      {nm && <span className="wl-between__way">{nm}</span>}{nm && time && ' '}
      {time && <span className="wl-between__time">{time}{tag && <>{' '}<Tag>{tag}</Tag></>}</span>}
    </p>
  );
}
