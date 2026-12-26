// The core never answered since the page was opened: nothing is known, so nothing is shown but that. A place can't be opened either.
import { UNANSWERED } from '../../stage/sentence.ts';
import { Sentence } from '../../ui/base/Sentence.tsx';
import { AppShell } from '../../ui/shell/AppShell.tsx';
import { NavRail } from '../../ui/shell/NavRail.tsx';
import type { Place } from '../../wire/place.ts';
import { places } from '../registry.ts';

export function NoAnswer({ place }: { place: Place }) {
  return (
    <div className="wl-root">
      <AppShell title="wayPoint" place={place} nav={<NavRail places={places} label="Places" mark="wayPoint" />} header={null} stage={{ sentence: <Sentence tone="caution">{UNANSWERED}</Sentence>, line: null }} />
    </div>
  );
}
