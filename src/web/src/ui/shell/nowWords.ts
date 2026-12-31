import { Component, createElement, createRef, type ReactNode } from 'react';
import { lineClock, type LineClock } from '../line/lineClock.ts';
import { leaving, move, turns, wordsAt, type Moment } from '../line/move.ts';

interface WordsProps { moment?: Moment | null; clock?: LineClock; /** With the room of the fullest stage. */ fly?: boolean; children?: ReactNode }
/** The words as they were: a picture of them, and how much of it was there. */
interface Was { of: HTMLElement; share: number }
const left = leaving<{ moment: Moment; was: Was }>();

/** The sentence and the values. With another stage of the flight the old ones go and the new ones come in their place; the presses of a question are there at once. */
export class Words extends Component<WordsProps> {
  private place = createRef<HTMLDivElement>();
  private old: HTMLElement | null = null;
  private stop = () => {};
  private share = 1;

  /** Drawn, and no more than that: it can't be pressed, reached with the keys or read out. */
  private picture(): Was {
    // The new ones were not there yet: what is seen is still the picture before.
    if (this.old && this.share === 0) return { of: this.old, share: Number(this.old.style.opacity) };
    const place = this.place.current!, of = place.cloneNode(true) as HTMLElement;
    for (const e of of.querySelectorAll('.wl-app-shell__was, .wl-app-shell__ask, .wl-said')) e.remove();
    for (const e of [of, ...of.querySelectorAll('*')]) for (const name of ['id', 'role', 'tabindex', 'aria-live', 'data-v', 'data-press']) e.removeAttribute(name);
    this.show('', of);
    of.classList.add('wl-app-shell__was');
    of.setAttribute('aria-hidden', 'true');
    of.setAttribute('inert', '');
    Object.assign(of.style, { position: 'absolute', top: '0', left: '0', pointerEvents: 'none', width: `${place.offsetWidth}px` });
    return { of, share: this.share };
  }
  private end() {
    this.stop();
    this.stop = () => {};
    this.old?.remove();
    this.old = null;
    this.share = 1;
    this.show('');
    this.place.current?.style.removeProperty('position');
  }
  /** The new words, but not a question: that can be pressed at once. */
  private show(share: number | '', on: HTMLElement | null = this.place.current) {
    for (const e of on?.querySelectorAll<HTMLElement>(':scope > .wl-app-shell__values, :scope > .wl-app-shell__said > :not(.wl-app-shell__ask)') ?? []) {
      e.style.opacity = `${share}`;
      e.style.pointerEvents = share === 0 ? 'none' : '';
    }
  }
  private go({ of, share }: Was) {
    this.end();
    const { clock = lineClock } = this.props, place = this.place.current!;
    if (!clock.moves()) return;
    this.old = of;
    // Where the frequency stands under the words, the old ones end above it, however high they were.
    const side = place.parentElement?.querySelector<HTMLElement>('.wl-app-shell__side');
    if (side && side.offsetLeft === place.offsetLeft) Object.assign(of.style, { bottom: '0', overflow: 'hidden' });
    place.append(of);
    place.style.position = 'relative';
    const draw = (ms: number) => {
      const now = wordsAt(ms);
      this.share = now.in;
      of.style.opacity = `${share * now.out}`;
      this.show(now.in);
    };
    draw(0);
    this.stop = move(clock, (along, ms) => (along === 1 ? this.end() : draw(ms)));
  }

  override getSnapshotBeforeUpdate(before: WordsProps): Was | null { return turns(before.moment, this.props.moment) && (this.props.clock ?? lineClock).moves() ? this.picture() : null; }
  override componentDidMount() {
    const found = left.found();
    if (found && turns(found.moment, this.props.moment)) this.go(found.was);
  }
  override componentDidUpdate({ moment: before }: WordsProps, _: unknown, was: Was | null) {
    const { moment } = this.props;
    if (was) this.go(was);
    else if (this.old && (!moment || moment.flight !== before?.flight)) this.end();
    // A sentence that is new on the way comes with the others.
    else if (this.old) this.show(this.share);
  }
  override componentWillUnmount() {
    const { moment } = this.props;
    if (moment && (this.props.clock ?? lineClock).moves()) left.leave({ moment, was: this.picture() });
    this.stop();
  }
  override render() { return createElement('div', { className: `wl-app-shell__now${this.props.fly ? ' wl-app-shell__now--fly' : ''}`, ref: this.place }, this.props.children); }
}
