// Every place where the page differs in structure from its design frame, and why. skeleton.test.ts takes these
// out before it compares, and fails on an 'omitted', 'replaced' or 'added' entry that matches nothing.
// The nav, header, strip, main, board and its columns, now band, side, bar, scrim and sheet can't be listed.

export interface NotDesigned {
  /** The frames it holds for ("05 f1"). */
  frames: string[];
  /** Matched in the design frame ('omitted', 'replaced'), in the page ('added') or in both ('data'). */
  selector: string;
  kind: 'omitted' | 'replaced' | 'added' | 'data';
  reason: string;
  /** What the page has in its place. */
  page?: string;
  /** Keep the children. */
  unwrap?: boolean;
  /** Keep the element and take only this class off. */
  dropClass?: string;
}

// Flights that began by themselves have no airport to draw.
const airportless = ['06 f1', '06 f2', '06 f16'];

/** The frames drawn for a flight with a plan. */
const planned = [
  ...['f35', 'f8', 'f9', 'f14', 'f17', 'f18', 'f23', 'f29', 'f30', 'f31'].map((f) => `04 ${f} plan`),
  ...['f1', 'f2', 'f3', 'f5', 'f6', 'f7', 'f8', 'f9'].map((f) => `05 ${f} plan`),
  // The SimBrief and VATSIM flight is a planned flight too.
  ...['f10', 'f14', 'f29', 'f30', 'f31'].map((f) => `04 ${f} vatsim`),
  ...['f1', 'f3', 'f5', 'f6', 'f8', 'f9'].map((f) => `05 ${f} vatsim`),
];

/** Every Prepare frame: the flight before it leaves the stand. */
const prepare = ['04 f1 vamsys', '04 f7 vamsys', '04 f10 vatsim', '04 f11 vatsim', '04 f14 plan', '04 f14 vatsim', '04 f16', '04 f17 plan', '04 f17', '04 f18 plan', '04 f19 vamsys', '04 f20 vamsys', '04 f23 plan', '04 f24 vatsim', '04 f25 vatsim', '04 f26 vatsim', '04 f27 vatsim', '04 f29 plan', '04 f29 vatsim', '04 f30 plan', '04 f30 vatsim', '04 f31 plan', '04 f31 vatsim', '04 f32 vatsim', '04 f33 vatsim', '04 f35 plan', '04 f36', '04 f8 plan', '04 f9 plan'];

/** The Insights frames, drawn before round 14 put the place and its line where the date was. */
const insightsFrames = Array.from({ length: 15 }, (_, i) => `12 f${i + 1}`);

export const notDesigned: NotDesigned[] = [
  { frames: ['04 f36', '06 f1', ...prepare, ...planned], selector: '.ol-apps__note', kind: 'added', reason: 'Plan 1.0.9, pieces 2 and 8: since when the flight is tracked and when that ends, as 17-flight draws the Apps sheet; these frames are older.' },
  { frames: ['01 f4', '01 f5'], selector: '.wp-find-help', kind: 'added', reason: 'Step 6q: "Where do I find it?" under each value the first run asks for; the frames are older.' },
  { frames: insightsFrames, selector: '.wp-flight-header__title', kind: 'omitted', reason: 'Round 14 (15-logbook) puts the place and its line here; the Insights frames still draw the date.' },
  { frames: insightsFrames, selector: '.wp-place', kind: 'added', reason: 'The place and its line of round 14, as 15-logbook draws them.' },
  { frames: insightsFrames, selector: '.wp-clock__date', kind: 'added', reason: 'The date moved under the clock in round 14.' },
  { frames: ['12 f12'], selector: '.wp-seed__title > .wp-tip', kind: 'added', reason: 'The tip on bringing in VATSIM history (round 14, tip.log.import); the Insights frame is older.' },
  { frames: ['04 f36', ...planned], selector: '.wp-status-row .wp-tile-badge', kind: 'added', reason: 'A tool row that is running draws its tick in (6j tool-start motion); the frames show the static row.' },
  { frames: prepare, selector: '.fx-pass--flight', kind: 'added', reason: 'Step 6n, proposal C running: after Dispatch the boarding pass stays, its chain the progress, with Stop.' },
  { frames: ['12 f12', '12 f13'], selector: '.wp-seed__body ~ .wp-seed__body', kind: 'added', reason: 'What a read found or an import left out; no frame draws these lines.' },
  { frames: ['12 f12'], selector: '.wp-seed .wp-button--ghost', kind: 'added', reason: 'Not now: a preview is dropped without bringing it in; no frame draws it.' },
  { frames: ['12 f12'], selector: '.wp-panel > .wp-button--primary', kind: 'added', reason: 'Start a flight stays reachable before the first flight.' },
  { frames: ['12 f13'], selector: '.wp-seed > .wp-facts ~ div', kind: 'added', reason: 'Bring in again and Remove the imported history; no frame draws them.' },
  { frames: ['12 f13'], selector: '.wp-page > section ~ div', kind: 'added', reason: 'Start a flight stays reachable before the first flight.' },
  { frames: ['12 f13'], selector: '.wp-logbook__row ~ .wp-logbook__row', kind: 'data', reason: 'A row for each session.' },
  { frames: ['04 f26 vatsim', '04 f29 vatsim', '05 f1 vatsim', '05 f3 vatsim', '05 f5 vatsim', '05 f6 vatsim', '05 f8 vatsim'], selector: '.wp-flight-header__id > button', kind: 'added', reason: 'Owner statement 52: Track on VATSIM Radar while VATSIM says online; no frame draws it.' },
  { frames: ['05 f1 plan', '05 f2 plan', '05 f3 plan', '05 f5 plan', '05 f6 plan', '05 f7 plan', '05 f1 vatsim', '05 f3 vatsim', '05 f5 vatsim', '05 f6 vatsim'],
    selector: '.wp-flight-header__id > a', kind: 'added', reason: 'Charts (1.0.6): the route in Navigraph Charts; the frames are older.' },
  { frames: ['04 f10 vatsim', '04 f29 vatsim', '05 f1 vatsim', '05 f3 vatsim', '05 f5 vatsim', '05 f6 vatsim', '05 f8 vatsim'], selector: '.wp-read-line', kind: 'added', reason: 'Plan 1.0.8, 4.3: when VATSIM was last read. Drawn in the gallery (Read line); the frames are older.' },
  { frames: ['12 f11'], selector: '.wp-logbook__num > small', kind: 'data', reason: 'A unit stands beside a number that is told.' },
  { frames: ['12 f9'], selector: '.wp-legend__swatch > .wp-chart__best', kind: 'data', reason: 'The newer plan mark stands only when one was read.' },
  { frames: ['12 f9'], selector: '.wp-legend__swatch > .wp-chart__seg', kind: 'data', reason: 'A swatch for each piece the evening has.' },
  { frames: ['12 f9'], selector: '.wp-caught__item ~ .wp-caught__item', kind: 'data', reason: 'A row for each thing caught.' },
  { frames: ['12 f9'], selector: '.wp-caught__what > span', kind: 'data', reason: 'A detail is told when one is stored.' },
  { frames: ['12 f10'], selector: '.wp-airport__name', kind: 'omitted', reason: 'Airport names need airport data.' },
  { frames: ['12 f11'], selector: '.wp-airport__name', kind: 'omitted', reason: 'Airport names need airport data.' },
  { frames: ['12 f10', '12 f11'], selector: '.wp-logbook__row ~ .wp-logbook__row', kind: 'data', reason: 'A row for each flight.' },
  { frames: ['12 f5', '12 f6'], selector: '.wp-table tbody tr ~ tr', kind: 'data', reason: 'A row for each airframe or route flown.' },
  { frames: ['12 f6'], selector: '.wp-airport__name', kind: 'omitted', reason: 'Airport names need airport data.' },
  { frames: ['12 f6'], selector: '.wp-page__row ~ section.wp-panel', kind: 'added', reason: 'The list of airports, the way to one airport; no frame draws it.' },
  { frames: ['12 f8'], selector: '.wp-city-card__facts', kind: 'omitted', reason: 'The name of the airport needs airport data.' },
  { frames: ['12 f8'], selector: '.wp-city-card__art', kind: 'omitted', reason: 'A skyline needs airport data.' },
  { frames: ['12 f8'], selector: '.wp-page__row--wide > section.wp-panel[aria-labelledby="f8-rw"]', kind: 'omitted', reason: 'The runway plot needs runway data.' },
  { frames: ['12 f8'], selector: '.wp-page__row--wide', kind: 'omitted', unwrap: true, reason: 'Without the runway plot the taxi times stand alone.' },
  { frames: ['12 f3'], selector: '.wp-milestone ~ .wp-milestone', kind: 'data', reason: 'A card for each milestone reached.' },
  { frames: ['12 f1', '12 f14'], selector: '.wp-insights__change', kind: 'added', reason: 'The goal form is opened from here; no frame draws it.' },
  { frames: ['12 f1', '12 f14'], selector: '.wp-goal__note', kind: 'data', reason: 'The thing to try depends on the latest flights.' },
  { frames: ['12 f2', '12 f15'], selector: '.wp-panel > .wp-panel__sub', kind: 'added', reason: 'The own range sentence; no frame draws it.' },
  { frames: ['12 f3'], selector: '.wp-chart__svg > *', kind: 'data', reason: 'What is inside a chart depends on the flights.' },
  { frames: ['12 f1', '12 f14', '12 f2', '12 f15', '12 f4', '12 f5', '12 f6', '12 f8', '12 f9', '12 f10', '12 f11'], selector: '.wp-popover__footer', kind: 'data', reason: 'The footer stands on scores only.' },
  { frames: ['12 f4', '12 f5'], selector: '.wp-type-card__art > *', kind: 'data', reason: 'No type has a drawing of its own: one outline for all.' },
  { frames: ['12 f2', '12 f15'], selector: '.wp-vital__plan', kind: 'data', reason: 'A line that depends on what is known.' },
  { frames: ['12 f2', '12 f15'], selector: '.wp-page__row--wide', kind: 'added', reason: 'The frames draw the one page You as two viewports; the lower one is set beside 12 f3.' },
  { frames: ['12 f1', '12 f14', '12 f2', '12 f15', '12 f4', '12 f5', '12 f6', '12 f8', '12 f9', '12 f10', '12 f11', '12 f12'], selector: '.wp-chart__svg > *', kind: 'data', reason: 'What is inside a chart depends on the flights.' },
  { frames: ['12 f2', '12 f15'], selector: '[aria-labelledby="rate-title"] .wp-chart__caption', kind: 'data', reason: 'Said when a landing cannot be told.' },
  { frames: ['12 f4'], selector: '[aria-labelledby="landings-title"] .wp-chart__caption', kind: 'data', reason: 'Said when a landing cannot be told.' },
  { frames: ['12 f4', '12 f5'], selector: 'small[data-left]', kind: 'data', reason: 'Said when a value of the figure cannot be told.' },
  // Data lines: drawn when there is something to say. Each holds only for the frames where the example flight and the
  // design differ in it; everywhere else the line is compared like any other element.
  { frames: ['05 f1', '05 f7', '05 f8'], selector: '.wp-vital__also', kind: 'data', reason: 'A line that depends on what is known at that moment.' },
  { frames: ['11 f1', '11 f1 cant-tell', '11 f1 plan', '11 f1 vatsim', '11 f8'], selector: '.wp-answer__band dd, .wp-answer__coach', kind: 'data', reason: 'The answer says what was measured: a figure, or Can\'t tell with its icon; the line to try only when there is one.' },
  { frames: ['04 f36', '05 f1', '05 f7', '05 f8', '06 f1', '06 f15', '11 f3', '11 f3 cant-tell', '11 f3 scored'], selector: '.wp-vital__plan', kind: 'data', reason: 'A line that depends on what is known at that moment.' },
  { frames: ['04 f36', '05 f1', '05 f7', '05 f8', '06 f1', '11 f3', '11 f3 cant-tell', '11 f3 scored'], selector: '.wp-vital__flag', kind: 'data', reason: 'A line that depends on what is known at that moment.' },
  { frames: ['04 f36', '05 f1', '05 f7', '05 f8', '06 f1', '06 f15', '06 f16', '11 f3', '11 f3 cant-tell', '11 f3 scored'], selector: '.wp-vital__unit', kind: 'data', reason: 'A line that depends on what is known at that moment.' },
  { frames: ['04 f36', '05 f1', '05 f7', '05 f8', '06 f15', '06 f16'], selector: '.wp-also__note', kind: 'data', reason: 'A line that depends on what is known at that moment.' },
  { frames: ['05 f1', '05 f7', '05 f8', '06 f1', '11 f1', '11 f3', '11 f3 cant-tell', '11 f3 scored', '11 f1 vatsim'], selector: '.wp-popover__footer', kind: 'data', reason: 'A line that depends on what is known at that moment.' },
  { frames: ['06 f1'], selector: '.wp-measure__rows dd > svg', kind: 'data', reason: 'A line that depends on what is known at that moment.' },
  { frames: ['06 f2'], selector: '.wp-stage__fact', kind: 'data', reason: 'A line that depends on what is known at that moment.' },
  { frames: ['06 f15'], selector: '.wp-profile__next', kind: 'data', reason: 'A line that depends on what is known at that moment.' },
  { frames: ['06 f15'], selector: '.wp-profile__mark', kind: 'data', reason: 'A line that depends on what is known at that moment.' },
  { frames: ['06 f15', '05 f6 plan', '05 f6 vatsim'], selector: '.wp-profile__gear', kind: 'data', reason: 'A line that depends on what is known at that moment.' },
  { frames: ['06 f15', '05 f6 plan', '05 f6 vatsim'], selector: '.wp-profile__aircraft circle', kind: 'data', reason: 'A line that depends on what is known at that moment.' },
  { frames: ['06 f1'], selector: '.wp-vital__value--words', dropClass: 'wp-vital__value--words', kind: 'data', reason: 'A value given in words.' },

  { frames: ['05 f1', '05 f7', '05 f5 plan', '05 f6 plan', '05 f1 plan', '05 f7 plan', '05 f5 vatsim', '05 f6 vatsim', '05 f1 vatsim'], selector: '.wp-vital__art', kind: 'replaced', reason: 'The runway drawing needs an airport source; the vital is drawn without art.' },
  { frames: ['05 f1', '05 f7', '05 f5 plan', '05 f6 plan', '05 f1 plan', '05 f7 plan', '05 f5 vatsim', '05 f6 vatsim', '05 f1 vatsim'], selector: '.wp-vital__text', unwrap: true, kind: 'replaced', reason: 'Without art the vital needs no text column.' },
  { frames: ['05 f1', '05 f7', '05 f5 plan', '05 f6 plan', '05 f1 plan', '05 f7 plan', '05 f5 vatsim', '05 f6 vatsim', '05 f1 vatsim'], selector: '.wp-vital--art', dropClass: 'wp-vital--art', kind: 'replaced', reason: 'No art.' },

  { frames: ['04 f36', '04 f35 plan'], selector: '.wp-run', kind: 'omitted', reason: 'These states have no run of starting; the starting states draw it.' },
  { frames: ['05 f1', '06 f1'], selector: '.wp-ahead__list', page: '.wp-ahead > .wp-wx__note', kind: 'replaced', reason: 'Without a plan there is nothing ahead to list.' },
  { frames: ['05 f7', '05 f8', '05 f7 plan', '05 f8 plan', '05 f8 vatsim'], selector: '.wp-ahead', kind: 'omitted', reason: 'The gate, asks and debrief it lists are not built.' },
  { frames: ['05 f8', '05 f8 plan', '05 f8 vatsim'], selector: '.wp-inline-note', kind: 'omitted', reason: 'The disconnect reminder needs GSX.' },
  { frames: ['04 f36', '05 f1', '05 f7', '05 f8', '06 f1', '06 f15', '06 f16', '11 f1', '04 f35 plan', '04 f8 plan', '04 f9 plan', '04 f17 plan', '04 f18 plan', '04 f23 plan', '04 f29 plan', '05 f1 plan', '05 f2 plan', '05 f3 plan', '05 f5 plan', '05 f6 plan', '05 f7 plan', '05 f8 plan'], selector: '.wp-city-card', kind: 'omitted', reason: 'Needs a destination and weather.' },
  { frames: ['06 f3'], selector: '.wp-board__aside > .wp-card', kind: 'omitted', reason: 'The network is not connected.' },

  { frames: ['05 f1', '05 f7', '05 f8'], selector: '.wp-ask__later', kind: 'omitted', reason: 'There are no queued asks.' },
  { frames: ['06 f1', '06 f16', '05 f1 plan', '05 f2 plan', '05 f3 plan', '05 f5 plan', '05 f6 plan', '05 f1 vatsim', '05 f3 vatsim', '05 f5 vatsim', '05 f6 vatsim'], selector: '.wp-menu__item ~ .wp-menu__item', kind: 'omitted', reason: 'Of the menu only the Flight record is built.' },
  { frames: ['05 f8', '05 f8 plan', '05 f8 vatsim'], selector: '.wp-ask', page: '.wp-action-bar__next', kind: 'replaced', reason: 'The report ask needs a booking; the bar has its quiet line.' },

  { frames: ['06 f1', '06 f2', '06 f3', '11 f1'], selector: '.wp-flight-header__callsign', kind: 'omitted', reason: 'There is no callsign without a booking.' },

  { frames: ['06 f2'], selector: '.wp-dialog__cols .wp-sourced-value ~ .wp-sourced-value', kind: 'omitted', reason: 'Only one thing can\'t be told without a plan and a network.' },
  { frames: ['06 f2'], selector: '.wp-stage:last-child:not(.wp-stage__subs *)', kind: 'added', reason: 'Debrief: the record keeps nine entries, as in 04 and 05.' },

  // The strip of a planned flight (06) against the one that draws itself.
  { frames: airportless, selector: '.wp-profile__cap--dep > .wp-anchor', page: '.wp-profile__cap--dep > .wp-profile__cap-empty', kind: 'replaced', reason: 'The departure airport is not known.' },
  { frames: airportless, selector: '.wp-profile__cap--dep', dropClass: 'wp-profile__cap--empty', kind: 'data', reason: 'No airport.' },
  { frames: ['06 f1', '06 f2'], selector: '.wp-profile__cap--arr', dropClass: 'wp-profile__cap--empty', kind: 'data', reason: 'No airport.' },
  { frames: ['06 f1', '06 f2'], selector: '.wp-profile__cap--arr > .wp-profile__cap-empty', kind: 'added', reason: 'The arrival airport is not known.' },
  { frames: ['06 f1', '06 f2'], selector: '.wp-profile__cap--arr > :not(.wp-profile__cap-empty)', kind: 'omitted', reason: 'No arrival airport or planned arrival time.' },
  { frames: ['06 f15'], selector: '.wp-profile__cap--arr > .wp-profile__block', kind: 'added', reason: 'On stand: the on-blocks time.' },
  { frames: ['06 f1', '06 f2'], selector: '.wp-profile__stage, .wp-profile__dot, .wp-profile__marker', kind: 'omitted', reason: 'Planned stages and events need a plan.' },
  { frames: ['06 f1', '06 f2'], selector: '.wp-profile__plan', dropClass: 'wp-profile__plan--none', kind: 'data', reason: 'There is no planned line.' },
  { frames: ['06 f15'], selector: 'path.wp-profile__plan', kind: 'data', reason: 'On stand there is no way ahead.' },
  { frames: ['04 f36', '06 f15', '11 f5', '11 f5 plan'], selector: '.wp-profile__cap--dep .wp-airport__name, .wp-profile--debrief .wp-airport__name', kind: 'omitted', reason: 'There is no airport data: the code as typed.' },

  // The Start page: five of the design's six scenarios are built.

  // The debrief.
  { frames: ['11 f1', '11 f1 plan', '11 f1 vatsim'], selector: '.wp-only-wide', dropClass: 'wp-only-wide', kind: 'data', reason: 'The meta line is short enough for every width.' },
  { frames: ['11 f1', '11 f1 plan', '11 f1 vatsim'], selector: '.wp-trip', kind: 'omitted', reason: 'City cards need airport data.' },
  { frames: ['11 f1'], selector: '.wp-times__plan, .wp-times__delta', kind: 'omitted', reason: 'There is no plan to compare with.' },
  { frames: ['11 f1', '11 f1 plan', '11 f1 vatsim'], selector: '.wp-action-bar__actions > :not(.wp-button--primary)', kind: 'omitted', reason: 'Reports and the debrief\'s Disconnect are not built.' },
  { frames: ['11 f1', '11 f1 cant-tell', '11 f1 plan', '11 f1 vatsim'], selector: '.wp-action-bar__actions > .wp-button--ghost', kind: 'added', reason: 'Fly on from here (1.0.6); the frames are older.' },
  { frames: ['11 f3', '11 f3 cant-tell', '11 f3 scored', '11 f3 plan'], selector: '.wp-touchdown', dropClass: 'wp-touchdown--stack', kind: 'data', reason: 'Stacked at every width, as there is no runway figure beside the lead.' },
  { frames: ['11 f3', '11 f3 cant-tell', '11 f3 scored', '11 f3 plan'], selector: '.wp-stats > .wp-vital:nth-of-type(n+4)', kind: 'omitted', reason: 'Touchdown point, centreline and wind need the runway.' },
  { frames: ['11 f3 cant-tell'], selector: '.wp-touchdown__say', kind: 'omitted', reason: 'Without a landing rate nothing is said of it.' },
  { frames: ['11 f3', '11 f3 cant-tell', '11 f3 scored', '11 f3 plan'], selector: '.wp-touchdown > figure', kind: 'omitted', reason: 'The runway figure needs an airport source.' },
  { frames: ['11 f5'], selector: 'path.wp-profile__plan', kind: 'omitted', reason: 'There is no planned line.' },
  { frames: ['11 f5'], selector: '.wp-profile__stage, .wp-profile__dot, .wp-profile__marker', kind: 'omitted', reason: 'Stage names and event markers need a plan.' },
  { frames: ['11 f5'], selector: '.wp-profile__cap--arr > .wp-anchor', page: '.wp-profile__cap--arr > .wp-profile__cap-empty', kind: 'replaced', reason: 'The arrival airport is not proven by anything wayPoint reads.' },
  { frames: ['11 f5'], selector: '.wp-profile__cap--arr > .wp-profile__art', kind: 'omitted', reason: 'No arrival airport, so no skyline.' },
  { frames: ['11 f5'], selector: '.wp-profile__cap--arr', dropClass: 'wp-profile__cap--empty', kind: 'data', reason: 'No arrival airport.' },
  { frames: ['11 f5'], selector: '.wp-facts--4 > div:nth-of-type(n+3)', kind: 'omitted', reason: 'Levels and wind in cruise are not told by the debrief.' },
  { frames: ['11 f5'], selector: '.wp-facts--4 small', kind: 'omitted', reason: 'There is no plan to compare the tops with.' },
  { frames: ['11 f5'], selector: '.wp-facts--4', dropClass: 'wp-facts--4', kind: 'data', reason: 'Two facts.' },
  { frames: ['11 f5'], selector: '.wp-facts--3', kind: 'omitted', reason: 'Fuel by phase can\'t be told.' },
  { frames: ['11 f5', '11 f5 plan'], selector: '.wp-panel__tools > a', kind: 'omitted', reason: 'There is no report page.' },
  { frames: ['11 f5', '11 f5 plan'], selector: '[aria-labelledby="evening-title"] .wp-anchor', kind: 'added', reason: 'Every figure says how it was measured.' },
  { frames: ['11 f5'], selector: '.wp-goal__note', kind: 'omitted', reason: 'The evening note needs a plan.' },
  { frames: ['11 f5 plan'], selector: '.wp-goal__note', kind: 'omitted', reason: 'The note tells of checks saved at pushback, which wayPoint does not keep.' },
  { frames: ['04 f17'], selector: '.wp-ask__later', kind: 'omitted', reason: 'There are no queued asks.' },
  { frames: ['04 f17'], selector: '.wp-ask__actions > .wp-button--primary', kind: 'omitted', reason: 'An ask never launches anything: wayPoint starts programs once, after Start.' },

  // The flight with a plan. The frames are drawn from one example flight with its airports, weather, network and
  // aircraft; wayPoint has none of those yet, and its own flight stands at other figures.
  ...['.wp-vital__also', '.wp-vital__plan', '.wp-vital__flag', '.wp-vital__unit', '.wp-popover__footer', '.wp-also__note',
    '.wp-tool-strip__tiles', '.wp-tool-strip .wp-visually-hidden']
    .map((selector): NotDesigned => ({ frames: planned, selector, kind: 'data', reason: 'A line that depends on what the sim, the plan and the tools say at that moment.' })),
  { frames: planned, selector: '.wp-vital__value--words', dropClass: 'wp-vital__value--words', kind: 'data', reason: 'A value given in words.' },
  { frames: planned, selector: '.wp-ahead__item ~ .wp-ahead__item', kind: 'data', reason: 'Ahead lists what the plan gives; the design lists runways, gates and calls as well.' },
  { frames: planned, selector: '.wp-airport__name', kind: 'omitted', reason: 'There is no airport data.' },
  { frames: ['04 f8 plan'], selector: '.wp-trip', kind: 'omitted', reason: 'City cards need airport data.' },
  { frames: ['04 f8 plan', '04 f10 vatsim'], selector: '.wp-plan__facts > div:nth-of-type(5)', kind: 'added', reason: 'The status of the plan in the aircraft has no frame; the owner asked for it (statement 46).' },
  { frames: ['04 f8 plan'], selector: '.wp-plan__facts div:last-of-type small', kind: 'omitted', reason: 'The alternate\u2019s city needs airport data.' },
  { frames: ['04 f8 plan', '04 f17 plan', '04 f18 plan'], selector: '.wp-ask__actions > .wp-button--primary', kind: 'omitted', reason: 'An ask never launches anything: wayPoint starts programs once, after Start.' },
  { frames: ['04 f17 plan', '04 f18 plan'], selector: '.wp-ask__later', kind: 'omitted', reason: 'No ask follows the load ask in this flow.' },
  { frames: ['04 f23 plan', '04 f29 plan', '04 f29 vatsim'], selector: '.wp-ask__later', kind: 'omitted', reason: 'Nothing is queued behind this ask in this flow.' },
  { frames: ['04 f35 plan', '04 f8 plan', '04 f9 plan'], selector: '.wp-ask-queue__item ~ .wp-ask-queue__item', kind: 'data', reason: 'The queue holds the asks of this flow, which is shorter.' },
  { frames: ['04 f35 plan', '04 f8 plan', '04 f9 plan'], selector: '.wp-ask-queue__note', kind: 'omitted', reason: 'Nothing here is done by wayPoint itself.' },
  { frames: ['04 f17 plan'], selector: '.wp-loading__item:first-of-type', kind: 'omitted', reason: 'Nothing says whether an aircraft is loaded before it is at the origin.' },
  { frames: ['04 f9 plan'], selector: '.wp-action-bar__next', page: '.wp-ask', kind: 'replaced', reason: 'An ask of this flow is still open there.' },
  { frames: ['04 f9 plan'], selector: '.wp-differ__actions > .wp-button:nth-of-type(3)', kind: 'added', reason: 'SimBrief is read only on a press, so a corrected plan needs one: "Read the plan again".' },
  { frames: ['04 f9 plan'], selector: '.wp-flight-header__callsign', kind: 'added', reason: 'The plan is picked, so its callsign is shown.' },
  { frames: ['05 f1 plan', '05 f1 vatsim'], selector: '.wp-profile__next', kind: 'omitted', reason: 'The next point on the ground is a runway, which needs airport data.' },
  { frames: ['05 f1 plan', '05 f1 vatsim'], selector: '.wp-profile__dot--est', kind: 'data', reason: 'Drawn where an estimate has moved off the plan.' },
  { frames: ['05 f6 plan', '05 f6 vatsim'], selector: '.wp-gates', kind: 'omitted', reason: 'The approach gates need the runway.' },

  { frames: planned.filter((f) => f.startsWith('04')), selector: '.wp-stage--sub ~ .wp-stage--sub', kind: 'data', reason: 'The record lists the asks of this flow, which is shorter.' },
  { frames: planned.filter((f) => f.startsWith('05')), selector: '.wp-app__bar > .wp-ask__later, .wp-ask__later', kind: 'omitted', reason: 'There are no asks in flight in this flow.' },

  { frames: ['04 f35 plan', '04 f9 plan'], selector: '.wp-stage__subs', kind: 'added', reason: 'The record lists this flow\'s open asks under Prepare; these frames draw the stage alone.' },
  { frames: planned.filter((f) => f.startsWith('05')), selector: '.wp-stage__fact', kind: 'data', reason: 'A stage\'s fact depends on what was recorded and planned by then.' },
  { frames: ['05 f5 plan', '05 f5 vatsim'], selector: '.wp-action-bar__actions > .wp-button', kind: 'omitted', reason: 'Divert is not built.' },
  { frames: ['05 f6 plan', '05 f6 vatsim'], selector: '.wp-action-bar__actions', kind: 'added', reason: 'The record stays reachable as without a plan.' },
  { frames: ['04 f30 plan', '04 f30 vatsim'], selector: '.wp-ask-queue__item', kind: 'data', reason: 'The rows are compared one by state in this frame\'s own test.' },
  { frames: ['04 f30 plan', '04 f30 vatsim'], selector: '.wp-ask-queue__note', kind: 'omitted', reason: 'Nothing here is done by wayPoint itself.' },

  { frames: ['01 f3'], selector: '.wp-list-row__suffix', kind: 'data', reason: 'Which programs say where they were found differs from the frame\'s example.' },


  // The first run: five scenarios and the tools they use.
  { frames: ['01 f2', '01 f3', '01 f4', '01 f5'], selector: '.wp-step:nth-of-type(4)', kind: 'omitted', reason: 'Look and units is not built.' },
  { frames: ['01 f2', '01 f3', '01 f4', '01 f5'], selector: '.wp-step:nth-of-type(4)', kind: 'added', reason: 'Protect with a PIN is the fourth step; the frame draws Look and units there.' },
  { frames: ['01 f1'], selector: '.wp-trip', kind: 'omitted', reason: 'City cards need airport data.' },
  { frames: ['01 f3'], selector: '.wp-list-row:nth-of-type(2)', kind: 'omitted', reason: 'Fenix is not looked for.' },
  { frames: ['01 f3'], selector: '.wp-card__header > button', kind: 'omitted', reason: 'There is no rule for adding a program yet.' },
  { frames: ['01 f10', '01 f11'], selector: '.wp-list-row:nth-of-type(6), .wp-list-row:nth-of-type(8)', kind: 'omitted', reason: 'The vAMSYS sign-in and Look and units are not built.' },
  { frames: ['01 f10', '01 f11'], selector: '.wp-wizard__note[data-note="flows"]', kind: 'added', reason: '13-organisation: the line that says what wayPoint does and that Flows switches it off.' },
  { frames: ['01 f10', '01 f11'], selector: '.wp-list-row:nth-of-type(2) .wp-icon-tile:nth-of-type(2)', kind: 'omitted', reason: 'Fenix is not looked for.' },

  // A scenario that still needs its setup.

  // Before off blocks the bar ends in "More" for "Cancel this flight", which is placed without a frame.
  { frames: ['04 f36', '04 f17', '04 f10 vatsim', '04 f29 vatsim', ...['f35', 'f8', 'f9', 'f17', 'f18', 'f23', 'f29'].map((f) => `04 ${f} plan`)], selector: '.wp-action-bar__actions', kind: 'added', reason: 'Cancel this flight is offered until the aircraft leaves the blocks; the frames draw no menu there.' },

  // From off blocks on "More" also ends the flight, which is placed without a frame.
  { frames: ['05 f1', '05 f7', '05 f1 plan', '05 f7 plan', '05 f1 vatsim'], selector: '.wp-action-bar__actions', kind: 'added', reason: 'End this flight is offered while a flight is open and can no longer be cancelled; the taxi frames draw no menu.' },
  { frames: ['06 f1', '06 f15', '06 f16', ...['05 f2', '05 f3', '05 f5'].map((f) => `${f} plan`), ...['05 f3', '05 f5'].map((f) => `${f} vatsim`)], selector: '.wp-menu__item--danger', kind: 'added', reason: 'End this flight is offered while a flight is open and can no longer be cancelled; the frames draw the menu without it.' },

  // The scores, the notes, the approach and the first flight.
  { frames: ['11 f2 landing', '11 f8 landing', '11 f6'], selector: '.wp-score__part:nth-of-type(n+4) .wp-score__max, .wp-score__part:nth-of-type(n+4) .wp-score__fill', kind: 'omitted', reason: 'Aiming zone and centreline are left out without runway data: no points and no filled bar.' },
  { frames: ['11 f2 landing', '11 f8 landing', '11 f6'], selector: '.wp-score__part:nth-of-type(n+4) .wp-score__points > .wp-icon', kind: 'added', reason: 'A left out part carries the icon of what cannot be told.' },
  { frames: ['11 f2 landing', '11 f2 flight', '11 f8 landing', '11 f8 flight', '11 f6'], selector: '.wp-score__cond > li:nth-of-type(n+2)', kind: 'omitted', reason: 'Gusts and weather need a runway and a METAR; being online is said as the reason On time is left out.' },
  { frames: ['11 f6'], selector: '.wp-coach[data-kind="good"] > .wp-coach__history', kind: 'omitted', reason: 'The frame\'s line is about the aiming zone, which needs a runway.' },
  { frames: ['11 f6'], selector: '.wp-milestone:nth-of-type(2), .wp-milestone:nth-of-type(4)', kind: 'omitted', reason: 'A milestone that is not proven is not shown: this flight had no destination and was not on VATSIM.' },
  { frames: ['11 f4'], selector: '.wp-popover__footer', kind: 'omitted', reason: 'There are no flap names: a position is shown by its number.' },
  { frames: ['11 f4'], selector: 'path.wp-chart__line[data-kind="plan"]', kind: 'omitted', reason: 'No geometric 3 degree line is drawn (owner\'s answer).' },
  { frames: ['11 f4'], selector: '.wp-legend__item:nth-of-type(2)', kind: 'omitted', reason: 'So there is no legend item for it.' },
  { frames: ['11 f4'], selector: '.wp-chart__svg > line, .wp-chart__svg > .wp-chart__tick, .wp-chart__svg > circle, .wp-chart__svg > .wp-chart__note, .wp-chart__svg > rect, .wp-chart__svg > .wp-chart__seg-name, .wp-chart__svg > svg:not(.wp-chart__lines)', kind: 'data', reason: 'Grid lines, ticks, gates, their notes, flap segments and the gear marker follow what was flown.' },

  // The debrief of a planned flight.
  { frames: ['11 f5 plan'], selector: '.wp-facts--4 > div:nth-of-type(n+4)', kind: 'omitted', reason: 'The planned wind is compared in the Flight score panel, not in the plan panel.' },
  { frames: ['11 f3 plan'], selector: '.wp-vital__flag', kind: 'data', reason: 'A line that depends on what is known at that moment.' },
  { frames: ['11 f3 plan'], selector: '.wp-vital__unit', kind: 'data', reason: 'A line that depends on what is known at that moment.' },
  { frames: ['11 f1 plan'], selector: '.wp-popover__footer', kind: 'data', reason: 'A line that depends on what is known at that moment.' },
  { frames: ['04 f23 plan'], selector: '.wp-now-band .wp-progress', kind: 'omitted', reason: 'The boarding bar is drawn once, in the Loading panel.' },
  { frames: ['05 f3 plan', '05 f3 vatsim'], selector: '.wp-now-band > .wp-vital:nth-of-type(4)', kind: 'omitted', reason: 'Headwind against the plan is not compared yet.' },
  { frames: ['05 f5 plan', '05 f6 plan', '05 f5 vatsim', '05 f6 vatsim'], selector: '.wp-now-band > .wp-vital', kind: 'data', reason: 'The band of the approach is drawn from the runway, which needs airport data; the page keeps its recorded readouts.' },
  { frames: ['05 f6 plan', '05 f6 vatsim'], selector: '.wp-ahead', kind: 'added', reason: 'Ahead lists the next fixes; the frame draws the approach gates in the band.' },
  { frames: ['11 f3 plan'], selector: '.wp-popover__footer', kind: 'data', reason: 'A line that depends on what is known at that moment.' },
  { frames: ['11 f3 plan'], selector: '.wp-vital__plan', kind: 'data', reason: 'A line that depends on what is known at that moment.' },
  // SimBrief and VATSIM.
  // The planning ask of 15 Dec: two presses named in its line instead of "One press.", and the registration as a fact.
  { frames: ['04 f20 vamsys'], selector: '.wp-ask__actions > [hidden]', kind: 'omitted', reason: 'The frame draws the swap pair hidden: after the press Done becomes the filled one, which the page does in its state.' },
  { frames: ['04 f20 vamsys'], selector: '.wp-ask__actions > .wp-button:nth-last-child(2)', kind: 'added', reason: 'The line names Done for a flight that tracks already, so Done is there before Open Pegasus is pressed.' },
  { frames: ['04 f32 vatsim', '04 f32 values', '04 f35 plan', '04 f35 values', '04 f35 picked'], selector: '.wp-ask__once', kind: 'omitted', reason: 'Owner, 15 Dec: the line names the two presses, Open SimBrief and Generate in SimBrief; it does not say "One press".' },
  { frames: ['04 f32 vatsim', '04 f32 values', '04 f35 plan', '04 f35 values', '04 f35 picked'], selector: '.wp-ask__fact:nth-of-type(4)', kind: 'added', reason: 'Owner, 15 Dec: the registration is passed on, so the ask lists it as a fact (Reg).' },
  { frames: ['04 f11 vatsim'], selector: '.wp-differ__actions > button:first-of-type', kind: 'omitted', reason: 'There is no airline site in this scenario.' },
  { frames: ['04 f27 vatsim', '04 f27 disconnect'], selector: '.wp-button--primary', kind: 'omitted', reason: 'The ask has no button that acts in vPilot.' },
  { frames: ['04 f10 vatsim', '04 f29 vatsim', '05 f1 vatsim', '05 f3 vatsim', '05 f5 vatsim', '05 f6 vatsim', '05 f8 vatsim'], selector: '.wp-city-card__city, .wp-city-card__time, .wp-city-card__wx > ul.wp-wx, .wp-city-card__art', kind: 'omitted', reason: 'The airport card has no name, time, weather or art: wayPoint reads none.' },
  { frames: ['04 f10 vatsim', '04 f29 vatsim'], selector: '.wp-trip', kind: 'omitted', reason: 'City cards need airport data.' },
  { frames: ['04 f10 vatsim'], selector: '.wp-plan__facts div:last-of-type small', kind: 'omitted', reason: 'The alternate\u2019s city needs airport data.' },
  { frames: ['04 f10 vatsim'], selector: '.wp-action-bar__next', page: '.wp-ask', kind: 'replaced', reason: 'The load ask is still open where the frame only waits for loading.' },
  { frames: ['04 f10 vatsim', '04 f29 vatsim', '05 f1 vatsim', '05 f3 vatsim', '05 f5 vatsim', '05 f6 vatsim', '05 f8 vatsim'], selector: '.wp-city-card__wx > .wp-wx__note ~ .wp-wx__note', kind: 'data', reason: 'The card says what the ATIS, the plan and the network give.' },
  { frames: ['05 f9 vatsim'], selector: '.wp-vital', dropClass: 'wp-vital--lead', kind: 'data', reason: 'The runway leads the band here; the frame draws its measure on the second vital.' },
  { frames: ['04 f10 vatsim', '04 f30 vatsim'], selector: '.wp-ask-queue__item ~ .wp-ask-queue__item', kind: 'data', reason: 'The queue holds the asks raised so far.' },
  { frames: ['04 f10 vatsim', '04 f30 vatsim'], selector: '.wp-ask-queue__note', kind: 'omitted', reason: 'Nothing here is done by wayPoint itself.' },
  { frames: ['04 f27 disconnect'], selector: '.wp-ask__values', kind: 'omitted', reason: 'There is nothing to copy to disconnect.' },
  // The aircraft rows of Start. Only the callsign row is in a frame (08 f7); the others were asked for by statement 41.
  // The cruise pins: the example flight's top is under an hour away, and its popovers have no footer.
  { frames: ['05 f3 pin'], selector: '.wp-vital__unit', kind: 'data', reason: 'Hours and minutes are two units; minutes alone are one.' },
  { frames: ['05 f3 pin'], selector: '.wp-popover__footer', kind: 'omitted', reason: "The footers speak of one aircraft's own computer and fuel." },
];

/** Asks and choices the design has no frame for: not built until a frame exists, or built and awaiting the owner ("built, owner to confirm"). */
export const needsFrame: { what: string; reason: string }[] = [
  { what: 'The Show my aircraft on the wallpaper row, built and awaiting the owner', reason: 'Placed without a frame, beside Plain background in flight.' },
  { what: 'The aircraft row, built and awaiting the owner', reason: 'Placed without a frame: the Start page has no aircraft picker in any frame (statement 41).' },
  { what: 'The registration and SimBrief type rows, built and awaiting the owner', reason: 'Placed without a frame (statement 41).' },
  { what: 'The departure row, built and awaiting the owner', reason: 'Placed without a frame (statement 41); the callsign row follows 08 f7.' },
  { what: 'Facts for airline and flight number in the planning ask', reason: 'The frame lists From, To, Type, Callsign and Off blocks; the airline and the flight number are passed without a fact (the ask adds Reg only).' },
  { what: 'The jumpseat ask', reason: 'Placed without a frame, owner to confirm.' },
  { what: 'The Refresh Pegasus ask', reason: 'Placed without a frame, owner to confirm.' },
  { what: 'The Complete the flight ask', reason: 'Placed without a frame, owner to confirm.' },
  { what: 'The aircraft check row', reason: 'Placed without a frame, owner to confirm.' },
  { what: 'The "Pegasus" and "Flight report" lines on Flows', reason: 'Placed without a frame, owner to confirm.' },
  { what: 'The account and apps sheets opened from Flows', reason: 'Placed without a frame, owner to confirm.' },
  { what: 'The countdown line "Completing your flight in Pegasus"', reason: 'Placed without a frame, owner to confirm.' },
  { what: 'The countdown line "Sending your report in Pegasus"', reason: 'Placed without a frame, owner to confirm.' },
  { what: 'The aircraft warning line inside the plan section', reason: 'Placed without a frame, owner to confirm.' },
  { what: 'Facts that copy when pressed', reason: 'Placed without a frame, owner to confirm.' },
  { what: 'The Settings page', reason: 'Placed without a frame, owner to confirm.' },
  { what: 'The Settings card "Wallpaper": thumbnails, tint strength and colour, "Plain background in flight" and its "Plain now" line', reason: 'Placed without a frame (design-system/wallpapers/preview.html is the only model), owner to confirm.' },
  { what: 'The solid strips behind headings and lists while a wallpaper shows', reason: 'Placed without a frame, owner to confirm.' },
  { what: 'The apps sheet\'s "Close my apps when MSFS closes" with its ticks', reason: 'Placed without a frame, owner to confirm.' },
  { what: 'The Settings card "The window" with its switch "Keep wayPoint on top"', reason: 'Placed without a frame, owner to confirm.' },
  { what: 'The message that the tools are about to close', reason: 'Placed without a frame, owner to confirm.' },
  { what: 'The lines naming the tools left open', reason: 'Placed without a frame, owner to confirm.' },
  { what: 'The lock card', reason: 'Placed without a frame, owner to confirm.' },
  { what: 'The first-run PIN step', reason: 'Placed without a frame, owner to confirm.' },
  { what: 'The lock button in the headers', reason: 'Placed without a frame, owner to confirm.' },
  { what: 'The More menu with Cancel this flight in the bar of Prepare', reason: 'Placed without a frame (menu pattern 06 f16), owner to confirm.' },
  { what: 'The End this flight item and its dialog', reason: 'Placed without a frame (menu pattern 06 f16, dialog pattern 06 f5), owner to confirm.' },
  { what: 'The Cancel this flight? dialog and its danger button', reason: 'Placed without a frame (pattern 06 f5), owner to confirm.' },
  { what: 'The search field, the no-match line and the fixed last entry of the aircraft list', reason: 'Placed without a frame, owner to confirm.' },
  { what: 'The livery and airline in each aircraft entry', reason: 'Placed without a frame, owner to confirm.' },
  { what: 'The words of the two From hints', reason: 'Placed without a frame; place and class follow 08 f7. Owner to confirm.' },
  { what: 'The Departure fact in the booking ask', reason: 'Placed without a frame, owner to confirm.' },
];

/** Parts that match the frame in structure but not in words. They stay in the comparison. */
export interface WordsDiffer {
  frames: string[];
  selector: string;
  /** Selectors inside `selector`; '' is the element itself. */
  parts: string[];
  reason: string;
}

export const wordsDiffer: WordsDiffer[] = [
  {
    frames: ['01 f4', '01 f5'],
    selector: '.wp-setup-id:nth-of-type(3)',
    parts: ['.wp-benefit', '.wp-setup-id__where', 'input', '.wp-field__row a'],
    reason: 'The frames draw this field and its structure is compared; the page words its benefit and where-to-find lines itself, its box is a text box with https:// as its hint, and its Skip link is named "Skip the airline site".',
  },
  {
    frames: ['01 f10', '01 f11'],
    selector: '.wp-list-row:nth-of-type(5)',
    parts: ['.wp-mono', 'a'],
    reason: 'The frames draw this row and its structure is compared; it shows the saved site\'s host in place of the frame\'s example, and its Change link is named after the row\'s title.',
  },
];
