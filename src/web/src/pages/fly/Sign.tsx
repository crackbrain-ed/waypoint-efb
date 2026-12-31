// The sign in the head of every page while the flight does not go as planned, and what it opens: who said it and when, and the way back.
import { useEffect, useRef, useState, type ReactNode } from 'react';
import { signOf } from '../../stage/emergency.ts';
import { useTools } from '../../tools.ts';
import { Button } from '../../ui/base/Button.tsx';
import { MoreList } from '../../ui/base/MoreList.tsx';
import { Popover } from '../../ui/overlay/Popover.tsx';
import type { HeaderProps } from '../../ui/shell/Header.tsx';
import type { Actions } from '../../wire/actions.ts';
import type { Told } from '../registry.ts';
import { GoingPanel } from './Going.tsx';

export function useSign(told: Told | null, lost: boolean, apart: boolean, actions: Actions): { head: HeaderProps['sign']; panel: ReactNode } {
  // The network's name in it comes with the catalogue.
  useTools();
  const [open, setOpen] = useState(false), opener = useRef<HTMLElement>(null), sign = told && signOf(told), close = () => setOpen(false);
  useEffect(close, [sign?.text]);
  if (!sign) return { head: undefined, panel: null };
  const id = sign.tone === 'wrong' ? 'emg.sign' : 'going.sign', over = { anchor: opener, open, onClose: close, heading: true, close: 'Close', narrow: true } as const;
  return {
    head: { icon: sign.icon, text: sign.text, tone: sign.tone, apart, wire: id, press: id, open, onPress: (from) => { opener.current = from; setOpen(!open); } },
    panel: sign.tone === 'plain' ? <Popover {...over} title={sign.text}><GoingPanel going={sign.going} lost={lost} actions={actions} /></Popover>
      : <Popover {...over} title={sign.list.title}><MoreList rows={sign.list.rows} actions={<Button kind="quiet" press="emg.turn" disabled={lost} onPress={() => { close(); void actions.press('emg.turn', { ...sign.end, on: false }); }}>End emergency</Button>} /></Popover>,
  };
}
