import { GROUND, xOf, yOf } from '../profile.ts';
import { eventProbe, eventTime, heightAt, labelPlaces, levelAnchors, type LabelMark, type PlanDrawing } from '../planProfile.ts';
import { stageSlug } from '../flightScreen.ts';

const MARKS = [
  { key: 'to', name: 'Take-off', anchor: 'end', level: false },
  { key: 'toc', name: 'Top of climb', anchor: 'start', level: true },
  { key: 'tod', name: 'Top of descent', anchor: 'end', level: true },
  { key: 'ld', name: 'Landing', anchor: 'end', level: false },
] as const;

/** The debrief's chart at a tablet's width: the page doesn't know its own. */
const DEBRIEF_CHART = 470;

const percent = (n: number) => `${Math.round(n * 100) / 100}%`;

/** The stage names under their part, and the events on the line: hollow is planned, filled is recorded. */
export function PlanMarks({ drawing, flownHeight, debrief = false }: {
  drawing: PlanDrawing; flownHeight: (time: number) => number; debrief?: boolean;
}) {
  const { scale, events, next, outline } = drawing;
  const x = (time: number) => percent(xOf(time, scale));
  const tops = events.toc && events.tod ? levelAnchors(xOf(events.toc.at, scale), xOf(events.tod.at, scale)) : null;
  const labels: LabelMark[] = MARKS.flatMap((mark) => {
    const e = events[mark.key];
    if (!e) return [];
    const anchor = tops && (mark.key === 'toc' || mark.key === 'tod') ? tops[mark.key] : mark.anchor;
    return [{ key: mark.key, x: xOf(e.at, scale), anchor, text: `${mark.name} ${eventTime(e)}`, words: e.words }];
  });
  // The live strip hides its labels where they would not fit; the debrief shows them.
  const places = debrief ? labelPlaces(labels, DEBRIEF_CHART) : {};
  return (
    <>
      {drawing.stages.map((stage) => {
        const half = (20 + stage.width) / 2;
        return (
          <svg className="wp-profile__stage" data-state={stage.state} data-fit={stage.tight ? 'tight' : undefined} x={percent(stage.x)} y={`${GROUND + 9.5}%`}
            width="1" height="1" overflow="visible" key={stage.id}>
            <svg className="wp-icon wp-profile__pict" x={-half} y="-8" width="16" height="16"><use href={`#i-stage-${stageSlug(stage.id)}`} /></svg>
            <svg className="wp-icon wp-profile__pict wp-profile__pict--alone" x="-8" y="-8" width="16" height="16"><use href={`#i-stage-${stageSlug(stage.id)}`} /></svg>
            <text className="wp-profile__stage-name" x={-half + 20} y="4.5">{stage.name}</text>
          </svg>
        );
      })}
      {(['off', 'on'] as const).flatMap((key) => {
        const e = events[key];
        if (!e) return [];
        return [
          <circle className="wp-profile__dot wp-profile__dot--plan" cx={x(e.plan)} cy={`${GROUND}%`} r="3.5" key={`${key} plan`} />,
          e.passed && <circle className="wp-profile__dot wp-profile__dot--actual" cx={x(e.at)} cy={`${GROUND}%`} r="3.5" key={`${key} actual`} />,
        ];
      })}
      {MARKS.map((mark) => {
        const e = events[mark.key];
        if (!e) return null;
        const isNext = mark.key === next || (next === 'off' && mark.key === 'to') || (next === 'on' && mark.key === 'ld');
        const height = mark.level ? heightAt(outline, e.plan) : 0;
        const dotY = percent(yOf(height));
        const place = places[mark.key];
        const anchor = place?.anchor ?? labels.find((l) => l.key === mark.key)!.anchor;
        const below = place?.row === 2;
        const labelX = percent(xOf(e.at, scale) + (anchor === 'end' ? -0.5 : 0.5));
        return (
          <g className="wp-profile__marker" data-passed={e.passed} data-next={isNext ? '' : undefined} data-probe={eventProbe(mark.name, e)} key={mark.key}>
            <line className="wp-profile__leader" x1={x(e.at)} x2={x(e.at)} y1={below ? '56' : '30'} y2={mark.level ? dotY : below ? '64' : '38'} />
            <circle className="wp-profile__dot wp-profile__dot--plan" cx={x(e.plan)} cy={dotY} r="3.5" />
            {e.passed && <circle className="wp-profile__dot wp-profile__dot--actual" cx={x(e.at)} cy={percent(yOf(flownHeight(e.at)))} r="3.5" />}
            {!e.passed && !e.missed && e.at !== e.plan && <circle className="wp-profile__dot wp-profile__dot--est" cx={x(e.at)} cy={dotY} r="2" />}
            <text className="wp-profile__label" x={labelX} y={below ? '39' : '13'} textAnchor={anchor}>
              <tspan className="wp-profile__event">{mark.name}</tspan> <tspan className="wp-profile__time">{eventTime(e)}</tspan>
            </text>
            <text className="wp-profile__delta" x={labelX} y={below ? '52' : '26'} textAnchor={anchor}>{e.words}</text>
            <circle className="wp-profile__hit" cx={x(e.at)} cy={dotY} r="12" />
          </g>
        );
      })}
    </>
  );
}

export const PlanSummaryText = ({ drawing }: { drawing: PlanDrawing }) => (
  <>{MARKS.map((mark) => {
    const e = drawing.events[mark.key];
    return e ? `${[mark.name, eventTime(e)].filter(Boolean).join(' ')}, ${e.words}. ` : '';
  })}</>
);

