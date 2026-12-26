// The quiet parts of a page that stand on the ground itself: fills, rings, tracks, rules and drawings. scripts/behindWords.mjs holds each against the page as it
// was before the picture was stronger: the same page with one even veil over the picture and the colours a page has without one.
const PARTS = [
  '.wl-working-ring__track', '.wl-nav-rail__count', '.wl-page-around__count', '.wl-switch__track', '.wl-step-list__track', '.wl-step-list__mark', '.wl-step-list__step::before', '.wl-steps-under__tick', '.wl-steps-under__step::before',
  '.wl-tag', '.wl-choice__option', '.wl-score-bar__part', '.wl-bars__bar', '.wl-progress__bar', '.wl-chart__grid', '.wl-chart__band', '.wl-type-strips__zone', '.wl-day-grid__day', '.wl-form-tape__tape::before', '.wl-form-tape__aim',
  '.wl-profile-chart__ground', '.wl-profile-chart__plan', '.wl-profile-chart__gap', '.wl-approach-chart__gate', '.wl-approach-chart__flaps', '.wl-approach-lanes__gate', '.wl-between__way', '.wl-globe__net', '.wl-globe__button', '.wl-net-state', '.wl-sun-mark__line', '.wl-line__path', '.wl-stretch__path', '.wl-line-node__mark', '.wl-tabs__tab', '.wl-button', '.wl-stamps__city', '.wl-picture-choice__picture',
  '.wl-where-to__field', '.wl-sector-mark__tick', '.wl-conditions__cloud', '.wl-conditions__storm', '.wl-conditions__bolt', '.wl-conditions__rain', '.wl-conditions__snow', '.wl-conditions__fog',
  '.wl-row', '.wl-app-rows__app', '.wl-event-list__row', '.wl-flight-list__row', '.wl-more-list__row', '.wl-page-around__also', '.wl-page-around__entries', '.wl-page-around__added', '.wl-page-logbook__wait', '.wl-page-logbook__bar', '.wl-page-insights-airports__place', '.wl-page-insights-evenings__catch', '.wl-page-insights__coming', '.wl-page-insights__empty', '.wl-page-insights-airports__row', '.wl-page-insights-airports__route', '.wl-page-insights-aircraft__type',
];
/** A box and the globe are shown by their border. Its ground is as solid as the pilot set it, and may well be as light or dark as the picture beside it. */
const BOXES = ['.wl-choice', '.wl-select-box', '.wl-text-field__input', '.wl-text-field--large'];
const HIDDEN = 'background: transparent !important; border-color: transparent !important; stroke: transparent !important; fill: transparent !important;';
/** Drawn: everything stands still. Hidden: only the parts are away, and what is in them stays. */
export function draw(what: 'all' | 'hidden' | 'done') {
  document.getElementById('pale')?.remove();
  if (what === 'done') return;
  const style = document.createElement('style');
  style.id = 'pale';
  style.textContent = `*, *::before, *::after { animation: none !important; transition: none !important; } ${what === 'hidden' ? `${PARTS.join(', ')} { ${HIDDEN} } ${BOXES.join(', ')} { border-color: transparent !important; } .wl-globe__sea { stroke: transparent !important; } .wl-wind-arrow--sky { opacity: 0 !important; }` : ''}`;
  document.head.append(style);
}
/** Where they are on the screen. */
export const places = () => [...PARTS, ...BOXES, '.wl-globe__sea', '.wl-wind-arrow--sky'].flatMap((name) => [...document.querySelectorAll(`.wl-app-shell ${name.replace('::before', '')}`)].map((e) => e.getBoundingClientRect())
  .filter((r) => r.width + r.height > 0 && r.bottom > 0 && r.top < innerHeight && r.right > 0 && r.left < innerWidth).map((r) => ({ what: name, at: [r.left - 2, r.top - 2, r.right + 2, r.bottom + 2] })));
