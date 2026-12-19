import type { BannerText } from '../viewModel.ts';
import { Icon } from './Icon.tsx';

export function Line({ banner, className }: { banner: BannerText; className: string }) {
  return (
    <div className={className} data-tone={banner.tone} role="status">
      <span className="wp-banner__icon"><Icon name={banner.icon} /></span>
      <p className="wp-banner__text">
        <span className="wp-banner__title">{banner.title}{banner.count && <span aria-hidden="true">{banner.count}</span>}</span>
        {banner.body && <span className="wp-banner__body">{banner.body}</span>}
      </p>
      {banner.action && (
        <span className="wp-banner__action">
          <button type="button" className={banner.action.primary ? 'wp-button wp-button--primary wp-button--sm' : 'wp-button wp-button--sm'} onClick={banner.action.run}>{banner.action.label}</button>
          {banner.second && (
            <button type="button" className="wp-button wp-button--ghost wp-button--sm" onClick={banner.second.run}>{banner.second.label}</button>
          )}
        </span>
      )}
    </div>
  );
}

/**
 * The design draws one banner; a second one needs a wrapper. A closing line is always wrapped: the two trees differ, so
 * a second line would else draw the countdown anew and take the focus from its button.
 */
export function Banner({ banners }: { banners: BannerText[] }) {
  if (banners.length === 0) return null;
  if (banners.length === 1 && !banners[0].id) return <Line banner={banners[0]} className="wp-app__banner wp-banner" />;
  return (
    <div className="wp-app__banner">
      {banners.map((banner) => <Line banner={banner} className="wp-banner" key={banner.id ?? banner.title} />)}
    </div>
  );
}
