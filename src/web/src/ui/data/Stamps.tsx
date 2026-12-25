export interface Stamp {
  code: string;
  /** The drawing's name, as "sofia". The page knows which airport has which; one without a city of its own has "airfield". */
  drawing: string;
  /** "27 Dec", "Home, 12 visits". Home is told by this word. */
  text: string;
}
export interface StampsProps {
  /** In the order they are given, as the newest and then home. All are shown, on a phone two in a row. */
  stamps: readonly Stamp[];
  /** Shown before the first landing. */
  empty: string;
}

// A stamp shows the middle of a drawing. The airfield has its tower and its windsock at the right.

/** The newest airports, each with its city, its code and a few words. The city is only decoration. */
export function Stamps({ stamps, empty }: StampsProps) {
  if (stamps.length === 0) return <p className="wl-stamps__empty">{empty}</p>;
  return (
    <ul className="wl-stamps">
      {stamps.map((s) => (
        <li key={s.code}>
          <svg className="wl-stamps__city" viewBox={`${s.drawing === 'airfield' ? 156 : 80} 0 240 120`} aria-hidden="true" focusable="false"><use href={`#sky-${s.drawing}`} xlinkHref={`#sky-${s.drawing}`} width="400" height="120" /></svg>
          <span className="wl-stamps__code">{s.code}</span><span className="wl-stamps__text">{s.text}</span>
        </li>
      ))}
    </ul>
  );
}
