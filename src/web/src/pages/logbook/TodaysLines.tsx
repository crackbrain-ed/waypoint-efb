// A lost connection, the countdown to closing, a changed program's question and the backup's line, over a page that has nothing of today's in it.
// They are today's lines with today's styles, so they stand beside the new frame. When the new frame has its own (E11b), this file goes, with its
// rules in before.css and the one element of LogbookPage.tsx that is it.
import type { ReactNode } from 'react';
import { Banner } from '../../components/Banner.tsx';
import { usePageBanners } from '../../useClosing.ts';
import type { Told } from '../registry.ts';

export function TodaysLines({ told, lost, children }: { told: Told; lost: boolean; children: ReactNode }) {
  return <div className="wl-page-logbook__lined"><div className="wl-page-logbook__lines"><Banner banners={usePageBanners([], told, lost)} /></div>{children}</div>;
}
