// What every Insights page shares: the rail, the header, the tabs and the panel's own shape.
import { useContext, useEffect, useRef, type ReactNode } from 'react';
import { createPortal } from 'react-dom';
import { BannerPlace } from '../bannerPlace.ts';
import type { Measure as Told } from '../flightScreen.ts';
import type { Snapshot } from '../state.ts';
import { usePageBanners } from '../useClosing.ts';
import { PopupsContext, usePopups } from '../usePopups.ts';
import type { BannerText } from '../viewModel.ts';
import { Banner } from './Banner.tsx';
import { StartHeader } from './Header.tsx';
import { Icon } from './Icon.tsx';
import { HowMeasured } from './Measure.tsx';
import { NavRail } from './NavRail.tsx';

export type Tab = 'home' | 'approach' | 'you' | 'aircraft' | 'type' | 'airports' | 'airport' | 'evenings' | 'logbook';
/** Where in Insights the pilot is; `key` names the type or the airport. */
export interface Sub { tab: Tab; key?: string }

const tabs: [Tab, string, string, Tab[]][] = [
  ['home', 'Insights', 'insights', ['approach']], ['logbook', 'Flights', 'logbook', []], ['you', 'You', 'user', []], ['aircraft', 'Aircraft', 'plane', ['type']],
  ['airports', 'Airports', 'globe', ['airport']], ['evenings', 'Evenings', 'timer', []],
];
const titles: Record<Tab, string> = {
  home: 'Insights', approach: '', you: 'You', aircraft: 'Aircraft', type: '', airports: 'Airports and routes', airport: '', evenings: 'Your evenings', logbook: 'Logbook',
};

export function Panel({ id, title, icon, sub, measure, tools, tight, children }: {
  id: string; title: string; icon: string; sub?: string; measure?: [string, Told]; tools?: ReactNode; tight?: boolean; children: ReactNode;
}) {
  return (
    <section className={tight ? 'wp-panel ix-tight' : 'wp-panel'} aria-labelledby={`${id}-title`}>
      <header className="wp-panel__head">
        <div>
          <h2 className="wp-panel__title" id={`${id}-title`}><Icon name={icon} />{title}</h2>
          {sub && <p className="wp-panel__sub">{sub}</p>}
        </div>
        {(measure || tools) && (
          <div className="wp-panel__tools">{tools}{measure && <HowMeasured id={`${id}-m`} title={measure[0]} measure={measure[1]} />}</div>
        )}
      </header>
      {children}
    </section>
  );
}

export function InsightsShell({ snapshot, lost, sub, onSub, told, subtitle, headTool, dialog, children }: {
  snapshot: Snapshot; lost: boolean; sub: Sub; onSub: (sub: Sub) => void;
  told: string | null; subtitle?: string; headTool?: () => ReactNode; dialog?: ReactNode; children: ReactNode;
}) {
  const app = useRef<HTMLDivElement>(null);
  // On a phone the tabs scroll sideways: the one shown is in sight.
  const tabList = useRef<HTMLElement>(null);
  useEffect(() => {
    const list = tabList.current, now = list?.querySelector<HTMLElement>('[aria-current]');
    if (list && now) list.scrollLeft = now.offsetLeft - (list.clientWidth - now.offsetWidth) / 2;
  }, [sub.tab]);
  const { popups } = usePopups(app, !!dialog, false, { pinned: false, hide: () => {} });
  const banners: BannerText[] = told ? [{ tone: 'needs-you', icon: 'needs-you', title: told, body: '' }] : [];
  const lines = usePageBanners(banners, snapshot, lost), above = useContext(BannerPlace);
  return (
    <PopupsContext.Provider value={popups}>
      <div className="wp-app" ref={app}>
        <NavRail snapshot={snapshot} page="logbook" />
        <StartHeader now={snapshot.now} place="logbook" update={snapshot.flight ? undefined : snapshot.update} />
        {above === undefined ? <Banner banners={lines} /> : above && createPortal(<Banner banners={lines} />, above)}
        <main className="wp-app__main">
          <div className="wp-app__content wp-page ix-page">
            <div className="ix-head">
              <nav className="wp-tabs ix-tabs" aria-label="Logbook pages" ref={tabList}>
                {tabs.map(([tab, name, icon, also]) => (
                  <a className="wp-tab" href="#" key={tab} aria-current={tab === sub.tab || also.includes(sub.tab) ? 'page' : undefined}
                    onClick={(e) => { e.preventDefault(); onSub({ tab }); }}>
                    <Icon name={icon} />{name}
                  </a>
                ))}
              </nav>
              {headTool && <span className="ix-how">{headTool()}</span>}
            </div>
            {titles[sub.tab] ? (
              <>
                {/* The tab says it already; a screen reader still needs the heading. */}
                <h1 className="wp-visually-hidden" tabIndex={-1}>{titles[sub.tab]}</h1>
                {subtitle && <p className="wp-page__sub">{subtitle}</p>}
              </>
            ) : sub.tab !== 'approach' && (
              <div className="wp-page__head">
                <div>
                  <p className="wp-page__crumb">
                    <a className="wp-button wp-button--ghost wp-button--sm" href="#"
                      onClick={(e) => { e.preventDefault(); onSub({ tab: sub.tab === 'type' ? 'aircraft' : 'airports' }); }}>
                      <Icon name="chevron-left" />{sub.tab === 'type' ? 'Aircraft' : 'Airports and routes'}
                    </a>
                  </p>
                </div>
              </div>
            )}
            {children}
          </div>
        </main>
        {dialog}
      </div>
    </PopupsContext.Provider>
  );
}
