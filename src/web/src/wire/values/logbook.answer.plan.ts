// The Logbook, the pages of the questions: the plan, the briefing, the route and the fuel.
import type { ValueRow } from '../rows.ts';

const PAGE = 'the page of its question', FLIGHT = 'the page of its newest flight', TOLD = ['stage/insights/told.ts'];
export const logbookAnswerPlan = {
  'ins.plan.spread': { shows: 'Air time, taxi out, taxi in, off blocks and on stand against the plan, a point for each flight', reads: ['insights.answers', 'insights.logbook'], page: PAGE, shape: ['stage/insights/plan.ts'], missing: { sign: 'not known' }, pace: 'open' },
  'ins.plan.left': { shows: 'How many flights can be told, where not all can', reads: ['insights.answers'], page: PAGE, shape: ['stage/insights/plan.ts'], missing: 'hide', pace: 'open' },
  'ins.plan.air': { shows: 'How many flights were close to the planned air time, with the wind and without it', reads: ['insights.answers'], page: PAGE, shape: ['stage/insights/plan.ts'], missing: { says: "that it can't be told" }, pace: 'open' },
  'ins.plan.tens': { shows: 'How far the air time was off the plan, first ten flights on the type and last ten', reads: ['insights.answers'], page: PAGE, shape: ['stage/insights/plan.ts'], missing: 'hide', pace: 'open' },
  'ins.told.wind': { shows: 'The wind along the way, as the plan told it and as it was met', reads: ['insights.logbook'], page: FLIGHT, shape: TOLD, missing: { says: "The wind along the way can't be drawn." }, pace: 'open' },
  'ins.told.gave': { shows: 'The wind told and met, and what the difference gave or cost', reads: ['insights.logbook'], page: FLIGHT, shape: TOLD, missing: { says: "that it can't be told, and why" }, pace: 'open' },
  'ins.told.of': { shows: 'How many flights the answer counts and which of them are listed', reads: ['insights.answers'], page: PAGE, shape: TOLD, missing: 'never', pace: 'open' },
  'ins.told.flights': { shows: 'The flights with a storm or rough air, told or met', reads: ['insights.answers', 'insights.logbook'], page: PAGE, shape: TOLD, missing: { sign: 'not known, or not recorded' }, pace: 'open' },
  'ins.route.flights': { shows: 'The flights on the route of the last flight', reads: ['insights.answers', 'insights.logbook'], page: PAGE, shape: ['stage/insights/route.ts'], missing: { sign: 'not known' }, pace: 'open' },
} as const satisfies Record<string, ValueRow>;
