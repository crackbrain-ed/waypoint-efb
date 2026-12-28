// A part of a page that falls alone: with a fault in it the rest of the page stands, and in its place stands that it can't be shown.
import { Component, createContext, useContext, type ReactNode } from 'react';
import { FaultContext, faultOf, type PageFault } from '../fault.ts';
import { CANT_SHOW } from '../stage/sentence.ts';
import { Sentence } from '../ui/base/Sentence.tsx';

interface SafeProps {
  /** Its name in wayPoint's log. Never anything of a flight. */
  part: string;
  /** What it is drawn from: with another one it is tried again. Left out: that of the part it stands in. */
  on?: unknown;
  /** What stands in its place. Left out: the sentence. */
  instead?: ReactNode;
  children?: ReactNode;
}

const OnContext = createContext<unknown>(null);

class Held extends Component<SafeProps & { tell: ((fault: PageFault) => void) | null }, { failed: { error: unknown } | null; on: unknown }> {
  override state = { failed: null as { error: unknown } | null, on: this.props.on };
  static getDerivedStateFromError = (error: unknown) => ({ failed: { error } });
  static getDerivedStateFromProps = ({ on }: SafeProps, was: { on: unknown }) => (Object.is(on, was.on) ? null : { on, failed: null });

  override componentDidCatch(error: unknown) {
    const { tell, part } = this.props;
    if (!tell) return;
    tell(faultOf(part, error));
    // Held for the pilot, and still an error of the page for whoever watches it.
    window.setTimeout(() => { throw error; });
  }

  override render() {
    const { failed } = this.state, { children, on, tell, instead = <div data-v="page.part"><Sentence tone="failed" icon="failed">{CANT_SHOW.part}</Sentence></div> } = this.props;
    if (failed && !tell) throw failed.error;
    return failed ? instead : <OnContext.Provider value={on}>{children}</OnContext.Provider>;
  }
}

export function Safe(props: SafeProps) {
  const tell = useContext(FaultContext), above = useContext(OnContext);
  return <Held {...props} on={'on' in props ? props.on : above} tell={tell} />;
}
