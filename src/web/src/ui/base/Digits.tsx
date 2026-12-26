const REEL = [0, 1, 2, 3, 4, 5, 6, 7, 8, 9];

/**
 * A number whose figures roll when they change; the others stand. The movement is the style's and ends by itself. `still`:
 * the reading is old, so a figure is only another one. A screen reader hears the number as one text.
 */
export function Digits({ text, still = false }: { text: string; still?: boolean }) {
  // Counted from the right, so that 1,000 to 999 keeps the place of the ones. All signs between two figures are one part.
  const parts = text.match(/\d|\D+/g) ?? [];
  return (
    <span className="wl-digits">
      <span className="wl-said">{text}</span>
      {parts.map((part, i) => {
        const place = parts.length - i;
        if (!/\d/.test(part)) return <span className={/[a-z]{3}/i.test(part) ? 'wl-digits__word' : undefined} key={place} aria-hidden="true">{part.replaceAll(' ', '\u00a0')}</span>;
        // A key of its own: a reading that is fresh again does not roll through from the first figure.
        return (
          <span className="wl-digits__cell" key={place} aria-hidden="true">
            {still
              ? <span className="wl-digits__reel" key="still"><span className="wl-digits__figure">{part}</span></span>
              : <span className="wl-digits__reel" key="rolls" style={{ transform: `translateY(${Number(part) * -10}%)` }}>{REEL.map((n) => <span className="wl-digits__figure" key={n}>{n}</span>)}</span>}
          </span>
        );
      })}
    </span>
  );
}
