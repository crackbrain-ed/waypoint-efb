import { useLayoutEffect, useRef } from 'react';

/** The still picture of "drawing" is the finished one: with less movement nothing is drawn step by step. */
export const views = ['drawing', 'mark', 'late'];

/** What public/start.js would have set on the page in each view. */
const SAID: Record<string, Record<string, string>> = { mark: { 'data-start': 'mark', 'data-start-waits': '' }, late: { 'data-start': 'late' } };

/** The start picture of index.html itself, which the build puts into gallery.html as a <template>. In light and dark it follows Windows. */
export default function Scene({ view = 'drawing' }: { view?: string }) {
  const place = useRef<HTMLDivElement>(null);
  useLayoutEffect(() => {
    const picture = document.querySelector<HTMLTemplateElement>('#start-picture')!;
    place.current!.replaceChildren(picture.content.cloneNode(true));
    // The drawing after 0.6 s: the line has passed the third point. There is nothing to stop with less movement.
    for (const part of place.current!.getAnimations({ subtree: true })) {
      part.pause();
      part.currentTime = 600;
    }
  }, [view]);
  return <div ref={place} {...SAID[view]} />;
}

/** The part that belongs to the view is the only one shown. */
export function check(view = 'drawing'): string[] {
  const want = { mark: '.start-still', late: '.start-late' }[view] ?? '.start-drawing';
  const shown = ['.start-drawing', '.start-still', '.start-late'].filter((part) => document.querySelector(part)?.checkVisibility());
  return shown.join() === want ? [] : [`shown: ${shown.join(', ') || 'nothing'}`];
}
