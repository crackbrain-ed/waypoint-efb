// The page of a question for the check of the maps, on the PC and on a phone. Its rows are in the scenes of Insights.
import { answerCases } from '../answerCases.ts';
import { openAnswer } from '../answerPages.ts';
import { openTwo, twoCases } from '../eveningPages.ts';
import { openPlan } from '../planPages.ts';
import { planCases } from '../planViews.ts';
import { openLanding } from '../landingPages.ts';
import { landingCases } from '../landingViews.ts';
import type { Scene } from '../coverage.ts';

export default async function logbookAnswers(): Promise<Scene[]> {
  const scenes: Scene[] = [];
  for (const place of ['pc', 'device'] as const) for (const [name, make] of Object.entries(answerCases)) {
    const { page, end } = await openAnswer(make(), { lock: { here: place } });
    scenes.push({ name: `The page of an answer, ${name}, on ${place}`, place, markup: page.app.outerHTML });
    end();
  }
  for (const place of ['pc', 'device'] as const) for (const [name, make] of Object.entries(twoCases)) {
    const { page, end } = await openTwo(make(), { lock: { here: place } });
    scenes.push({ name: `The page of an answer, ${name}, on ${place}`, place, markup: page.app.outerHTML });
    end();
  }
  for (const place of ['pc', 'device'] as const) for (const [name, make] of Object.entries(planCases)) {
    const { page, end } = await openPlan(make(), { lock: { here: place } });
    scenes.push({ name: `The page of the plan and the weather, ${name}, on ${place}`, place, markup: page.app.outerHTML });
    end();
  }
  for (const place of ['pc', 'device'] as const) for (const [name, make] of Object.entries(landingCases)) {
    const { page, end } = await openLanding(make(), { lock: { here: place } });
    scenes.push({ name: `The page of a landing, ${name}, on ${place}`, place, markup: page.app.outerHTML });
    end();
  }
  return scenes;
}
