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
const insightsFrames = [...Array.from({ length: 15 }, (_, i) => `12 f${i + 1}`), '18 f1', '18 f2'];

export const notDesigned: NotDesigned[] = [
  { frames: ['01 f4', '01 f5'], selector: '.wp-find-help', kind: 'added', reason: 'Step 6q: "Where do I find it?" under each value the first run asks for; the frames are older.' },
  { frames: insightsFrames, selector: '.wp-flight-header__title', kind: 'omitted', reason: 'Round 14 (15-logbook) puts the place and its line here; the Insights frames still draw the date.' },
  { frames: insightsFrames, selector: '.wp-place', kind: 'added', reason: 'The place and its line of round 14, as 15-logbook draws them.' },
  { frames: insightsFrames, selector: '.wp-clock__date', kind: 'added', reason: 'The date moved under the clock in round 14.' },
  { frames: ['12 f12'], selector: '.wp-seed__title > .wp-tip', kind: 'added', reason: 'The tip on bringing in VATSIM history (round 14, tip.log.import); the Insights frame is older.' },
  { frames: ['12 f12', '12 f13'], selector: '.wp-seed__body ~ .wp-seed__body', kind: 'added', reason: 'What a read found or an import left out; no frame draws these lines.' },
  { frames: ['12 f12'], selector: '.wp-seed .wp-button--ghost', kind: 'added', reason: 'Not now: a preview is dropped without bringing it in; no frame draws it.' },
  { frames: ['12 f12'], selector: '.wp-panel > .wp-button--primary', kind: 'added', reason: 'Start a flight stays reachable before the first flight.' },
  { frames: ['12 f13'], selector: '.wp-seed > .wp-facts ~ div', kind: 'added', reason: 'Bring in again and Remove the imported history; no frame draws them.' },
  { frames: ['12 f13'], selector: '.wp-page > section ~ div', kind: 'added', reason: 'Start a flight stays reachable before the first flight.' },
  { frames: ['12 f13'], selector: '.wp-logbook__row ~ .wp-logbook__row', kind: 'data', reason: 'A row for each session.' },
  { frames: ['12 f9'], selector: '.wp-legend__swatch > .wp-chart__best', kind: 'data', reason: 'The newer plan mark stands only when one was read.' },
  { frames: ['12 f9'], selector: '.wp-legend__swatch > .wp-chart__seg', kind: 'data', reason: 'A swatch for each piece the evening has.' },
  { frames: ['12 f9'], selector: '.wp-caught__item ~ .wp-caught__item', kind: 'data', reason: 'A row for each thing caught.' },
  { frames: ['12 f9'], selector: '.wp-caught__what > span', kind: 'data', reason: 'A detail is told when one is stored.' },
  { frames: ['12 f10'], selector: '.wp-airport__name', kind: 'omitted', reason: 'Airport names need airport data.' },
  { frames: ['12 f10'], selector: '.wp-logbook__row ~ .wp-logbook__row', kind: 'data', reason: 'A row for each flight.' },
  { frames: ['12 f5', '12 f6'], selector: '.wp-table tbody tr ~ tr', kind: 'data', reason: 'A row for each airframe or route flown.' },
  { frames: ['18 f1'], selector: '.ix-stamp__text > span', kind: 'omitted', reason: 'Airport names need airport data.' },
  { frames: ['18 f2'], selector: '.ix-gate-sq .wp-visually-hidden', kind: 'added', reason: 'What each column says, for a screen reader.' },
  { frames: ['12 f6'], selector: '.wp-airport__name', kind: 'omitted', reason: 'Airport names need airport data.' },
  { frames: ['12 f6'], selector: '.wp-page__row ~ section.wp-panel', kind: 'added', reason: 'The list of airports, the way to one airport; no frame draws it.' },
  { frames: ['12 f8'], selector: '.wp-city-card__facts', kind: 'omitted', reason: 'The name of the airport needs airport data.' },
  { frames: ['12 f8'], selector: '.wp-city-card__art', kind: 'omitted', reason: 'A skyline needs airport data.' },
  { frames: ['12 f8'], selector: '.wp-page__row--wide > section.wp-panel[aria-labelledby="f8-rw"]', kind: 'omitted', reason: 'The runway plot needs runway data.' },
  { frames: ['12 f8'], selector: '.wp-page__row--wide', kind: 'omitted', unwrap: true, reason: 'Without the runway plot the taxi times stand alone.' },
  { frames: ['12 f3'], selector: '.wp-milestone ~ .wp-milestone', kind: 'data', reason: 'A card for each milestone reached.' },
  { frames: ['12 f2', '12 f15'], selector: '.wp-panel > .wp-panel__sub', kind: 'added', reason: 'The own range sentence; no frame draws it.' },
  { frames: ['12 f3'], selector: '.wp-chart__svg > *', kind: 'data', reason: 'What is inside a chart depends on the flights.' },
  { frames: ['12 f2', '12 f15', '12 f4', '12 f5', '12 f6', '12 f8', '12 f9', '12 f10'], selector: '.wp-popover__footer', kind: 'data', reason: 'The footer stands on scores only.' },
  { frames: ['12 f4', '12 f5'], selector: '.wp-type-card__art > *', kind: 'data', reason: 'No type has a drawing of its own: one outline for all.' },
  { frames: ['12 f2', '12 f15'], selector: '[aria-labelledby="scores-title"]', kind: 'added', reason: 'The score trend left Insights home for You in 1.0.9.' },
  { frames: ['12 f2', '12 f15'], selector: '.wp-vital__plan', kind: 'data', reason: 'A line that depends on what is known.' },
  { frames: ['12 f2', '12 f15'], selector: '.wp-page__row--wide', kind: 'added', reason: 'The frames draw the one page You as two viewports; the lower one is set beside 12 f3.' },
  { frames: ['12 f2', '12 f15', '12 f4', '12 f5', '12 f6', '12 f8', '12 f9', '12 f10', '12 f12'], selector: '.wp-chart__svg > *', kind: 'data', reason: 'What is inside a chart depends on the flights.' },
  { frames: ['12 f2', '12 f15'], selector: '[aria-labelledby="rate-title"] .wp-chart__caption', kind: 'data', reason: 'Said when a landing cannot be told.' },
  { frames: ['12 f4'], selector: '[aria-labelledby="landings-title"] .wp-chart__caption', kind: 'data', reason: 'Said when a landing cannot be told.' },
  { frames: ['12 f4', '12 f5'], selector: 'small[data-left]', kind: 'data', reason: 'Said when a value of the figure cannot be told.' },
  { frames: ['11 f1', '11 f1 cant-tell', '11 f1 plan', '11 f1 vatsim', '11 f8'], selector: '.wp-answer__band dd, .wp-answer__coach', kind: 'data', reason: 'The answer says what was measured: a figure, or Can\'t tell with its icon; the line to try only when there is one.' },
  { frames: ['11 f1', '11 f1 plan', '11 f1 vatsim'], selector: '.ol-brief', kind: 'added', reason: 'The flight summary, drawn in 17 frame 14: it stands under the answer too.' },
  { frames: ['04 f36', '05 f1', '05 f7', '05 f8', '06 f1', '06 f15', '11 f3', '11 f3 cant-tell', '11 f3 scored'], selector: '.wp-vital__plan', kind: 'data', reason: 'A line that depends on what is known at that moment.' },
  { frames: ['04 f36', '05 f1', '05 f7', '05 f8', '06 f1', '11 f3', '11 f3 cant-tell', '11 f3 scored'], selector: '.wp-vital__flag', kind: 'data', reason: 'A line that depends on what is known at that moment.' },
  { frames: ['04 f36', '05 f1', '05 f7', '05 f8', '06 f1', '06 f15', '06 f16', '11 f3', '11 f3 cant-tell', '11 f3 scored'], selector: '.wp-vital__unit', kind: 'data', reason: 'A line that depends on what is known at that moment.' },
  { frames: ['05 f1', '05 f7', '05 f8', '06 f1', '11 f1', '11 f3', '11 f3 cant-tell', '11 f3 scored', '11 f1 vatsim'], selector: '.wp-popover__footer', kind: 'data', reason: 'A line that depends on what is known at that moment.' },
  { frames: ['04 f36', '05 f1', '05 f7', '05 f8', '06 f1', '06 f15', '06 f16', '11 f1', '04 f35 plan', '04 f8 plan', '04 f9 plan', '04 f17 plan', '04 f18 plan', '04 f23 plan', '04 f29 plan', '05 f1 plan', '05 f2 plan', '05 f3 plan', '05 f5 plan', '05 f6 plan', '05 f7 plan', '05 f8 plan'], selector: '.wp-city-card', kind: 'omitted', reason: 'Needs a destination and weather.' },

  { frames: ['06 f1', '06 f2', '06 f3', '11 f1'], selector: '.wp-flight-header__callsign', kind: 'omitted', reason: 'There is no callsign without a booking.' },

  { frames: ['06 f2'], selector: '.wp-dialog__cols .wp-status-row[data-status="ok"]', kind: 'omitted', reason: 'The row of the SimBrief plan: this flight has none.' },
  { frames: ['06 f2'], selector: '.wp-dialog__cols .wp-sourced-value ~ .wp-sourced-value', kind: 'omitted', reason: 'Only one thing can\'t be told without a plan and a network.' },
  { frames: ['04 f36', '06 f15', '11 f5', '11 f5 plan'], selector: '.wp-profile__cap--dep .wp-airport__name, .wp-profile--debrief .wp-airport__name', kind: 'omitted', reason: 'There is no airport data: the code as typed.' },

  // The Start page: five of the design's six scenarios are built.

  // The debrief.
  { frames: ['11 f1', '11 f1 plan', '11 f1 vatsim'], selector: '.wp-only-wide', dropClass: 'wp-only-wide', kind: 'data', reason: 'The meta line is short enough for every width.' },
  { frames: ['11 f1', '11 f1 plan', '11 f1 vatsim'], selector: '.wp-trip', kind: 'omitted', reason: 'City cards need airport data.' },
  { frames: ['11 f1'], selector: '.wp-times__plan, .wp-times__delta', kind: 'omitted', reason: 'There is no plan to compare with.' },
  { frames: ['11 f1', '11 f1 plan', '11 f1 vatsim'], selector: '.wp-action-bar__actions > :not(.wp-button--primary)', kind: 'omitted', reason: 'Reports and the debrief\'s Disconnect are not built.' },
  { frames: ['11 f1', '11 f1 plan', '11 f1 vatsim'], selector: '.wp-action-bar__icon', kind: 'omitted', reason: 'The frame\'s line is about VATSIM and has its icon; the page says "The flight is saved.", and that word stands without a check (1.0.11, N2b).' },
  { frames: ['11 f1', '11 f1 cant-tell', '11 f1 plan', '11 f1 vatsim'], selector: '.wp-action-bar__actions > .wp-button--ghost', kind: 'added', reason: 'Fly on from here (1.0.6); the frames are older.' },
  { frames: ['11 f3', '11 f3 cant-tell', '11 f3 scored', '11 f3 plan'], selector: '.wp-touchdown', dropClass: 'wp-touchdown--stack', kind: 'data', reason: 'Stacked at every width, as there is no runway figure beside the lead.' },
  { frames: ['11 f3', '11 f3 cant-tell', '11 f3 scored', '11 f3 plan'], selector: '.wp-stats > .wp-vital:nth-of-type(n+4)', kind: 'omitted', reason: 'Touchdown point, centreline and wind need the runway.' },
  { frames: ['11 f3 cant-tell'], selector: '.wp-touchdown__say', kind: 'omitted', reason: 'Without a landing rate nothing is said of it.' },
  { frames: ['11 f3', '11 f3 cant-tell', '11 f3 scored', '11 f3 plan'], selector: '.wp-touchdown > figure', kind: 'omitted', reason: 'The runway figure needs an airport source.' },
  { frames: ['11 f5'], selector: 'path.wp-profile__plan', kind: 'omitted', reason: 'There is no planned line.' },
  { frames: ['11 f5'], selector: '.wp-profile__stage, .wp-profile__dot, .wp-profile__marker', kind: 'omitted', reason: 'Stage names and event markers need a plan.' },
  { frames: ['11 f5'], selector: '.wp-profile__cap--arr > .wp-anchor', page: '.wp-profile__cap--arr > .wp-profile__cap-empty', kind: 'replaced', reason: 'The arrival airport is not proven by anything wayPoint reads.' },
  { frames: ['11 f5'], selector: '.wp-profile__cap--arr', dropClass: 'wp-profile__cap--empty', kind: 'data', reason: 'No arrival airport.' },
  { frames: ['11 f5'], selector: '.wp-facts--4 > div:nth-of-type(n+3)', kind: 'omitted', reason: 'Levels and wind in cruise are not told by the debrief.' },
  { frames: ['11 f5'], selector: '.wp-facts--4 small', kind: 'omitted', reason: 'There is no plan to compare the tops with.' },
  { frames: ['11 f5'], selector: '.wp-facts--4', dropClass: 'wp-facts--4', kind: 'data', reason: 'Two facts.' },
  { frames: ['11 f5'], selector: '.wp-facts--3', kind: 'omitted', reason: 'Fuel by phase can\'t be told.' },
  { frames: ['11 f5', '11 f5 plan'], selector: '.wp-panel__tools > a', kind: 'omitted', reason: 'There is no report page.' },
  { frames: ['11 f5', '11 f5 plan'], selector: '[aria-labelledby="evening-title"] .wp-anchor', kind: 'added', reason: 'Every figure says how it was measured.' },
  { frames: ['11 f5'], selector: '.wp-goal__note', kind: 'omitted', reason: 'The evening note needs a plan.' },
  { frames: ['11 f5 plan'], selector: '.wp-goal__note', kind: 'omitted', reason: 'The note tells of checks saved at pushback, which wayPoint does not keep.' },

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
  { frames: ['11 f3 plan'], selector: '.wp-popover__footer', kind: 'data', reason: 'A line that depends on what is known at that moment.' },
  { frames: ['11 f3 plan'], selector: '.wp-vital__plan', kind: 'data', reason: 'A line that depends on what is known at that moment.' },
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
  { what: 'The Settings card "Logbook" with the switch, the notice and the folder of the backups', reason: 'Placed without a frame, owner to confirm.' },
  { what: 'The lines about a backup that failed and about a damaged flights file', reason: 'Placed without a frame, owner to confirm.' },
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
