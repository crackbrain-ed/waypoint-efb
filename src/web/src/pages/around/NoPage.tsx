// The code of this page did not come: the frame and the other places stand, and one press loads wayPoint's page anew. After an update of
// wayPoint the old names of its files are gone, so asking for the same file again would not do.
import type { ReactNode } from 'react';
import { CANT_SHOW, noPage } from '../../stage/sentence.ts';
import { Button } from '../../ui/base/Button.tsx';
import { Sentence } from '../../ui/base/Sentence.tsx';
import { AppShell } from '../../ui/shell/AppShell.tsx';
import type { Place } from '../../wire/place.ts';

/** A test gives its own: there is nothing to load there. */
export const again = { load: () => window.location.reload() };

/** The sentence, and the press that loads the page anew. A part of a page that did not come has the same. */
export function missing(why: 'failed' | 'late' | 'fault') {
  const { tone, text, press } = why === 'fault' ? { ...noPage('failed'), text: CANT_SHOW.page } : noPage(why);
  return { sentence: <Sentence tone={tone} icon={tone === 'failed' ? 'failed' : null}>{text}</Sentence>, press: <Button icon="refresh" press={press.press} onPress={() => again.load()}>{press.label}</Button> };
}

export function NoPage({ why, place, nav, head }: { why: 'failed' | 'late' | 'fault'; place: Place; nav: ReactNode; head: ReactNode }) {
  const { sentence, press } = missing(why);
  return (
    <div className="wl-root">
      <AppShell title="wayPoint" place={place} nav={nav} header={head} stage={{ sentence, actions: press, line: null }} />
    </div>
  );
}
