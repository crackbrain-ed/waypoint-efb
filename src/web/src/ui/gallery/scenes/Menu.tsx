import { useRef, useState } from 'react';
import { Button } from '../../base/Button.tsx';
import { Menu } from '../../overlay/Menu.tsx';
import { Popover } from '../../overlay/Popover.tsx';
import { inWindow, Opens } from '../Opens.tsx';

export const views = ['closed', 'open'];

export default function Scene({ view = 'closed' }: { view?: string }) {
  const [open, setOpen] = useState(false), close = () => setOpen(false), anchor = useRef<HTMLDivElement>(null), press = () => {};
  return (
    <div style={{ padding: 32 }}>
      <Opens now={view !== 'closed'}><div ref={anchor} style={{ display: 'inline-block' }}><Button kind="link" press="example" onPress={() => setOpen(true)}>More</Button></div></Opens>
      <Popover anchor={anchor} open={open} onClose={close} title="More" close="Close" narrow>
        <Menu label="More" onClose={close} items={[
          { icon: 'route', text: 'Values now', press: 'values', onPress: press }, { icon: 'coffee', text: 'Step away', press: 'away', note: 'Available in cruise', disabled: true, onPress: press },
          { icon: 'globe', text: 'Radar', press: 'radar', outside: 'opens another window', href: 'https://example.test/' }]} />
      </Popover>
    </div>
  );
}

export const check = (view?: string) => (view === 'closed' ? [] : inWindow(innerWidth <= 700 ? '.wl-bottom-sheet' : '.wl-popover'));
