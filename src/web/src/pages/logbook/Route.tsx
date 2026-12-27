// What stands on the page of "The same route again?", under the answer.
import { useMemo } from 'react';
import { routeDrawn } from '../../stage/insights/route.ts';
import type { AnswerProps } from './answerPart.ts';
import { Shown } from './Shown.tsx';

export default function Route({ page, view, down }: AnswerProps<'route'>) {
  const table = useMemo(() => routeDrawn(page, view), [page, view]);
  return <section className="wl-page-insights__section" aria-labelledby="answer"><Shown {...table} wire="ins.route" down={down} /></section>;
}
