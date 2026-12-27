// The four pages of a landing as their scene of the gallery holds them.
import { source } from './dom.ts';
import { landingCases, type LandingCase } from './landingViews.ts';
import type { AnswerPages } from '../state.ts';

const { pageOf, words } = await source('/src/stage/insights/answers.ts') as typeof import('../stage/insights/answers.ts');
const { landingWords } = await source('/src/stage/insights/landings.ts') as typeof import('../stage/insights/landings.ts');
const { landingDrawn } = await source('/src/stage/insights/landing.ts') as typeof import('../stage/insights/landing.ts');
const { runwayDrawn } = await source('/src/stage/insights/runway.ts') as typeof import('../stage/insights/runway.ts');
const { windDrawn } = await source('/src/stage/insights/wind.ts') as typeof import('../stage/insights/wind.ts');
const { nightDrawn } = await source('/src/stage/insights/night.ts') as typeof import('../stage/insights/night.ts');

const by = { landing: landingDrawn, runway: runwayDrawn, wind: windDrawn, night: nightDrawn };
export const drawnFor = ({ insights, id, given }: LandingCase) => by[id](given.page as AnswerPages['landing'] & AnswerPages['runway'] & AnswerPages['wind'] & AnswerPages['night'], insights);
export const drawnLandings = () => ({ words: { ...landingWords, back: 'Insights', how: words.how }, drawn: Object.fromEntries(Object.entries(landingCases).map(([name, make]) => { const one = make(), { question, title, how } = pageOf(one.id, one.insights); return [name, { question, answer: title, how, ...drawnFor(one) }]; })) });
