// The approved drawing of a type, on its wheels. The general airliner of the set for a type nobody knows; until the file is here, and
// where it did not come, its place stays empty.
import { Aircraft } from '../../ui/line/Aircraft.tsx';
import { useAircraftDrawing } from '../aircraftDrawing.ts';

const WIDE = 384, HIGH = 150;
export function TypePlane({ type }: { type: string | null }) {
  const drawing = useAircraftDrawing(type);
  return <svg className="wl-page-insights-aircraft__plane" viewBox={`0 0 ${WIDE} ${HIGH}`} aria-hidden="true">{drawing && <Aircraft drawing={drawing} length={WIDE} x={WIDE / 2} y={HIGH - 2} pitch={0} gear grounded={1} />}</svg>;
}
