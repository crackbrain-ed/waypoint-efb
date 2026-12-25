import { skylineOf } from '../ui/lib/skyline.ts';

/**
 * An airport's city, or the airfield: decoration only, hidden from screen readers. Its box crops from the left, so the
 * landmarks on the right stay in sight; the place it stands in keeps it clear of the words.
 */
export const Skyline = ({ code }: { code: string | null | undefined }) => (
  <svg className="wp-skyline" viewBox="0 0 400 120" preserveAspectRatio="xMaxYMax slice" aria-hidden="true" focusable="false">
    <use href={`#${skylineOf(code)}`} />
  </svg>
);

/** The same drawing inside another drawing (the stand), standing on its ground line from x to x + width. */
export function SkylineIn({ code, x, ground, width }: { code: string | null | undefined; x: number; ground: number; width: number }) {
  const height = Math.round(width * 3) / 10;
  return <use className="ol-g-sky" href={`#${skylineOf(code)}`} x={x} y={Math.round((ground - height) * 10) / 10} width={width} height={height} aria-hidden="true" />;
}
