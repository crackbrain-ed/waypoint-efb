// The light and the weather on the page of a flight: the sky behind it, what stands under the line, and the airports in the foot with the
// list behind each name. The words come from stage/, the choice Brief or METAR is this browser's.
import { useContext, useEffect, useMemo, useRef, useState, useSyncExternalStore, type ReactNode } from 'react';
import { placeLine } from '../../wire/placeName.ts';
import { footOf } from '../../stage/foot.ts';
import { endsOf } from '../../stage/light.ts';
import type { StageDrawing } from '../../stage/model.ts';
import { cellsWithWas, type Was } from '../../stage/was.ts';
import { flightTime } from '../../stage/planFacts.ts';
import { lightOf } from '../../stage/sky.ts';
import type { ScreenStage } from '../../flightScreen.ts';
import { MoreList } from '../../ui/base/MoreList.tsx';
import type { LineProps } from '../../ui/line/Line.tsx';
import { skylineOf } from '../../ui/lib/skyline.ts';
import { Popover } from '../../ui/overlay/Popover.tsx';
import { Between } from '../../ui/weather/Between.tsx';
import type { Stage as Bands } from '../../ui/shell/AppShell.tsx';
import { Foot, Pictures, UnderLine, useShown, type Airport } from '../../ui/lib/airports.tsx';
import { read, subscribe, write } from '../../wire/keep.ts';
import { BehindContext } from '../Behind.tsx';
import { SkyOf, useAirportsOf } from '../PageSky.tsx';
import { OfpLink } from '../outside.tsx';
import type { PageProps } from '../registry.ts';

const MODES = { label: 'Weather as', brief: 'Briefing', press: 'wx.side' } as const;
const WIRES = { local: 'foot.local', zulu: 'foot.zulu', light: 'foot.daydark', then: 'foot.then', caution: 'foot.said' } as const;
const kept = { from: 'weatherFrom', to: 'weatherTo' } as const;

export interface AroundStage {
  sky: ReactNode;
  under: NonNullable<LineProps['children']>;
  bands: Pick<Bands, 'foot' | 'pictures' | 'between'>;
  /** The open list. */
  drawn: ReactNode;
  /** What the light on the line says, for who can't see it. */
  said: string[];
}

const NONE: Was = new Map();

/** The same as before while nothing in it has changed: what is drawn from it is not drawn again with every reading of the sim. */
function useSame<T>(now: T): T {
  const kept = useRef(now), was = useRef(''), text = JSON.stringify(now);
  if (was.current !== text) { was.current = text; kept.current = now; }
  return kept.current;
}

export function useAround({ told, lost, still, actions }: Pick<PageProps, 'told' | 'lost' | 'still' | 'actions'>, drawing: StageDrawing & { stage: ScreenStage }, event?: Parameters<typeof Foot>[0]['event'], was: Was = NONE, crowded = false): AroundStage {
  const bare = useContext(BehindContext).drawn !== null, infos = useAirportsOf(told), ends = endsOf(told, infos.from, infos.to), { stage, line } = drawing;
  const light = lightOf(told, stage, line, ends), names = { from: placeLine(infos.from), to: placeLine(infos.to) };
  const modes = useSame({ from: useSyncExternalStore(subscribe, () => read('weatherFrom')) ?? 'brief', to: useSyncExternalStore(subscribe, () => read('weatherTo')) ?? 'brief' });
  const foot = drawing.bare ? [] : footOf(told, stage, line, ends, names, { lost, top: drawing.values, modes }), airports = useSame(foot.map(({ list, ...a }): Airport => ({ ...a, cells: cellsWithWas(a, was), drawing: skylineOf(a.icao).slice('sky-'.length) }))), { shown, phone } = useShown(airports, stage === 'prepare');
  const [open, setOpen] = useState<Airport['end'] | null>(null), opener = useRef<HTMLElement>(null), there = shown.some((a) => a.end === open), list = there ? foot.find((a) => a.end === open)!.list : undefined;
  // Its airport is gone from the foot: coming back does not open it again.
  useEffect(() => { if (open !== null && !there) setOpen(null); }, [open, there]);
  // On the line the mark gives way to every other word, so its time stands in the lists too. It is the light on the way, not at the airport.
  const { mark } = light, sun = mark ? [{ wire: 'sky.mark', label: mark.kind === 'sunset' ? 'Sunset on your way' : 'Sunrise on your way', text: mark.time.split(' ')[1] }] : [];
  // On a phone, which shows one airport, it is in the list of the plan alone.
  const time = stage === 'prepare' && shown.length === 2 ? flightTime(told) : null;
  const bands = useMemo((): AroundStage['bands'] => (shown.length === 0 ? {} : {
    foot: <Foot airports={shown} phone={phone} crowded={crowded} ground={stage === 'prepare'} event={event} modes={MODES} wire="wx.brief" wires={WIRES} of={({ end }) => ({
      mode: modes[end], onMode: (mode) => write(kept[end], mode),
      more: { press: 'wx.more', open: open === end, onPress: (from) => { opener.current = from; setOpen(end); } },
    })} />,
    pictures: <Pictures airports={shown} phone={phone} still={still} bare={bare} />,
    ...(time && { between: <div data-v="more.flightTime"><Between time={time} tag="plan" /></div> }),
  }), [time, shown, phone, stage, modes, open, still, bare, event, crowded]);
  return {
    sky: <SkyOf heights={light.heights} />,
    under: (view, steps, taken, at) => <UnderLine view={view} steps={steps} taken={taken} aircraft={at} light={light} winds={drawing.picture.model.winds} airports={shown} still={still} />,
    bands,
    drawn: <Popover anchor={opener} open={list !== undefined} onClose={() => setOpen(null)} title={list?.title ?? ''} heading close="Close">{list && <MoreList rows={[...list.rows, ...sun]} actions={list.ofp && <OfpLink ofp={list.ofp} actions={actions} />} />}</Popover>,
    said: light.mark ? [light.mark.time] : [],
  };
}
