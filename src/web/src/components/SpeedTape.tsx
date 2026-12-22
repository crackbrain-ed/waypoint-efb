/** Pixels a knot. The window stands still; the scale runs behind it. */
const STEP = 2;
const MIDDLE = 86;

/** The indicated airspeed as a tape, the Mach number under it: the one place they stand on the page. The picture's own label says them in words. */
export function SpeedTape({ ias, mach }: { ias: number; mach: string | null }) {
  const shown = Math.round(ias);
  const first = Math.max(0, Math.ceil((shown - 60) / 10) * 10);
  const marks = Array.from({ length: 13 }, (_, i) => first + i * 10).filter((v) => v <= shown + 60);
  return (
    <g>
      <text className="ol-g-t ol-g-t--strong" x="0" y="20">IAS</text>
      <text className="ol-g-t" x="48" y="20" textAnchor="end">kt</text>
      <rect className="ol-g-ias" x="0" y="32" width="48" height="172" rx="8" />
      <svg x="0" y="32" width="48" height="172">
        <g className="ol-a-ias">
          <g style={{ transform: `translateY(${MIDDLE + shown * STEP}px)` }}>
            {marks.map((v) => (
              <g key={v}>
                <line className="ol-g-tick" x1={v % 20 ? 42 : 38} y1={-v * STEP} x2="48" y2={-v * STEP} />
                {/* Behind the window's own number none is readable. */}
                {v % 20 === 0 && Math.abs(v - shown) > 9 && <text className="ol-g-t ol-g-mono" x="34" y={-v * STEP + 4} textAnchor="end">{v}</text>}
              </g>
            ))}
          </g>
        </g>
      </svg>
      <path className="ol-g-iaswin" d="M6 104H42a6 6 0 0 1 6 6l6 8-6 8a6 6 0 0 1-6 6H6a6 6 0 0 1-6-6v-16a6 6 0 0 1 6-6Z" />
      <text className="ol-g-t ol-g-t--strong ol-g-mono ol-g-number" x="24" y="124" textAnchor="middle">{shown}</text>
      {mach !== null && <text className="ol-g-t ol-g-t--strong ol-g-mono" x="24" y="222" textAnchor="middle">{mach}</text>}
    </g>
  );
}
