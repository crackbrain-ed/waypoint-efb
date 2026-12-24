import { Button } from '../base/Button.tsx';
import { Icon } from '../base/Icon.tsx';

export interface BannerProps {
  tone?: 'plain' | 'caution';
  /** Its sign: a caution is not told by its colour alone. */
  icon: string;
  text: string;
  actions?: { text: string; press: string; onPress: () => void }[];
}

/** One line across the page about wayPoint itself. The page shows one at a time. */
export function Banner({ tone = 'plain', icon, text, actions = [] }: BannerProps) {
  return (
    <div className="wl-banner" data-tone={tone}>
      <Icon name={icon} size={18} />
      <p className="wl-banner__text" role="status">{text}</p>
      {actions.length > 0 && <span className="wl-banner__actions">{actions.map((a) => <Button key={a.press} kind="link" press={a.press} onPress={a.onPress}>{a.text}</Button>)}</span>}
    </div>
  );
}
