import { useEffect, useReducer, type ComponentType } from 'react';
import './Reached.css';
import { HELD, holdStates, unseen, type Held } from '../reached.ts';
import AppRows from './AppRows.tsx';
import Banner from './Banner.tsx';
import Button from './Button.tsx';
import Choice from './Choice.tsx';
import DayGrid from './DayGrid.tsx';
import Dialog from './Dialog.tsx';
import Door from './Door.tsx';
import EventLine from './EventLine.tsx';
import EventList from './EventList.tsx';
import AnswerList from './AnswerList.tsx';
import FigureTable from './FigureTable.tsx';
import FlightList from './FlightList.tsx';
import Globe from './Globe.tsx';
import Header from './Header.tsx';
import HowMeasured from './HowMeasured.tsx';
import LeadValue from './LeadValue.tsx';
import Menu from './Menu.tsx';
import MoreList from './MoreList.tsx';
import NavRail from './NavRail.tsx';
import NetState from './NetState.tsx';
import PinField from './PinField.tsx';
import ScoreBar from './ScoreBar.tsx';
import Sections from './Sections.tsx';
import SelectBox from './SelectBox.tsx';
import Stamps from './Stamps.tsx';
import StepList from './StepList.tsx';
import Tabs from './Tabs.tsx';
import Toast from './Toast.tsx';
import Cruise from './cruise.tsx';
import Value from './Value.tsx';
import WeatherBlock from './WeatherBlock.tsx';
import WhereTo from './WhereTo.tsx';

/** A control's own scene with every control in it under the mouse, pressed or reached by the keyboard. One that is reached by a key in its own scene is not here again. */
const SHOWN: Record<string, [Draw: ComponentType<{ view?: string }>, view: string | undefined, ...held: Held[]]> = {
  AppRows: [AppRows, 'parts', 'hover'], Button: [Button, 'states', 'hover', 'pressed'], Choice: [Choice, 'states', 'hover'], DayGrid: [DayGrid, undefined, 'focus'], Door: [Door, undefined, 'hover', 'focus'], EventLine: [EventLine, 'states', 'hover'],
  AnswerList: [AnswerList, undefined, 'hover', 'focus'], EventList: [EventList, 'states', 'hover', 'focus'], FigureTable: [FigureTable, 'opens', 'hover', 'focus'], FlightList: [FlightList, 'whole', 'hover', 'focus'], Globe: [Globe, undefined, 'hover', 'focus'], HowMeasured: [HowMeasured, 'closed', 'hover', 'focus'],
  LeadValue: [LeadValue, 'more', 'hover', 'focus'], Menu: [Menu, 'open', 'hover', 'focus'], NavRail: [NavRail, 'states', 'hover'], PinField: [PinField, 'states', 'focus'], Sections: [Sections, 'list', 'hover', 'focus'], SelectBox: [SelectBox, 'services', 'hover', 'focus'],
  Stamps: [Stamps, undefined, 'hover', 'focus'], StepList: [StepList, 'flow', 'hover'], Tabs: [Tabs, 'first', 'hover'], Value: [Value, 'opens', 'hover'], WeatherBlock: [WeatherBlock, 'more', 'hover', 'focus'], WhereTo: [WhereTo, undefined, 'hover', 'focus'],
  ScoreBar: [ScoreBar, 'pressed', 'focus'],
  // The stops of the line are pressed on the page alone.
  Line: [Cruise, 'flying', 'focus'], Banner: [Banner, undefined, 'focus'], Dialog: [Dialog, 'open', 'focus'], Header: [Header, 'states', 'focus'], MoreList: [MoreList, 'states', 'focus'], NetState: [NetState, undefined, 'focus'], Toast: [Toast, 'action', 'focus'],
};
export const views = Object.entries(SHOWN).flatMap(([name, [, , ...held]]) => held.map((h) => `${name}-${h}`));
export const kept: [number, number][] = [[1280, 800]], stillElsewhere = true;
const askedOf = (view: string) => view.split('-') as [string, Held];

export default function Scene({ view = views[0] }: { view?: string }) {
  const [name, held] = askedOf(view), [Draw, of] = SHOWN[name], [, again] = useReducer((n: number) => n + 1, 0);
  useEffect(() => { holdStates(); again(); }, []);
  return <div data-g-held={held}><Draw view={of} /></div>;
}

const LOOK = ['color', 'backgroundColor', 'borderTopColor', 'textDecorationLine', 'textDecorationColor', 'transform', 'outlineStyle', 'outlineWidth', 'outlineColor', 'opacity', 'fill', 'stroke'] as const;
/** The state looks otherwise than the control at rest, and every rule of the component for the mouse or a press is on something. The ring of the keyboard is one rule for all. */
export function check(view = views[0]): string[] {
  const [name, held] = askedOf(view), block = `wl${name.replace(/[A-Z]/g, (c) => `-${c.toLowerCase()}`)}`, wrong = (held === 'focus' ? [] : unseen(held, block)).map((rule) => `nothing here shows ${rule}`);
  const place = document.querySelector<HTMLElement>('[data-g-held]')!, parts = [...document.querySelectorAll(':is([data-g-held], body > .wl-root) :is(button, a, input, [tabindex="0"], [role="option"]), [data-g-held] :is(button, a, [tabindex="0"]) *')];
  const looks = () => parts.map((p) => { const style = getComputedStyle(p); return LOOK.map((k) => style[k]).join(); }), on = looks();
  place.dataset.gHeld = '';
  const off = looks();
  place.dataset.gHeld = held;
  if (!parts.length || on.every((look, i) => look === off[i])) wrong.push(`${name} looks the same with ${HELD[held].state} as without it`);
  return wrong;
}
