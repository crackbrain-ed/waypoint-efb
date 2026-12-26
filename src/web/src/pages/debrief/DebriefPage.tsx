// The debrief of a flight that was opened from a list. The flight that has just ended has the same page on Fly.
import { useContext } from 'react';
import { DebriefContext } from '../../debriefPage.ts';
import type { PageProps } from '../registry.ts';
import { Debrief } from './Debrief.tsx';

export default function DebriefPage(props: PageProps) {
  const opened = useContext(DebriefContext);
  return opened?.id ? <Debrief {...props} from={opened} flight={opened.id} own={false} key={opened.id} /> : props.instead;
}
