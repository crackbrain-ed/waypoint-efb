// Your passport: the newest stamps and home, and how many airports and countries there are.
import { passportOf, words } from '../../stage/insights/passport.ts';
import { Button } from '../../ui/base/Button.tsx';
import { Stamps } from '../../ui/data/Stamps.tsx';
import { skylineOf } from '../../ui/lib/skyline.ts';
import type { TabProps } from './tab.ts';
import { useCountries } from './useNames.ts';

export default function Passport({ view, onSub }: TabProps) {
  const { says, stamps } = passportOf(view, useCountries());
  return (
    <section className="wl-page-insights__section" aria-labelledby="passport">
      <div className="wl-page-insights__head">
        <h2 className="wl-page-logbook__title" id="passport">{words.passport}</h2>
        <Button kind="link" press="ins.pass.all" onPress={() => onSub({ tab: 'airports' })}>{words.airports}</Button>
        {says && <p className="wl-page-insights__sub">{says}</p>}
      </div>
      <div data-v="ins.pass"><Stamps stamps={stamps.map((s) => ({ ...s, drawing: skylineOf(s.code).replace('sky-', '') }))} empty={words.empty} /></div>
    </section>
  );
}
