// The two parts that Evenings and the page of its question share: the steps of one evening, and the evenings one after the other.
import { dotsLabel, dotWords, stepWords, words, type dotsOf, type stepsOf } from '../../stage/insights/evenings.ts';
import { EveningSteps } from '../../ui/data/EveningSteps.tsx';
import { TrendLine } from '../../ui/data/TrendLine.tsx';
import { useKept } from './useKept.ts';

export const Steps = ({ rows, note }: ReturnType<typeof stepsOf>) => (
  <div data-v="ev.steps"><EveningSteps {...stepWords} rows={rows} />{note && <p className="wl-page-insights__sub">{note}</p>}</div>
);

export function Dots({ points, side, scale, open }: Omit<ReturnType<typeof dotsOf>, 'title'> & { open: (id: string) => void }) {
  const [picked, pick] = useKept<string | null>('ev.dots', null);
  return <div data-v="ev.bars"><TrendLine {...dotWords} label={dotsLabel} points={points} side={side} scale={scale} value={picked ?? points.at(-1)!.id} press="ev.dots.pick" onPick={pick} onOpen={open} open={{ text: words.open, press: 'ev.dots.open' }} /></div>;
}
