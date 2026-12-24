import { useMemo } from 'react';
import { qrModules, qrPath } from '../ui/lib/qr.ts';

const QUIET = 4;

/** The address as a QR code, drawn here. Dark on a light tile in either theme: a phone camera needs the contrast. */
export function QrCode({ url }: { url: string }) {
  const { size, path } = useMemo(() => {
    const modules = qrModules(url);
    return { size: modules.length + QUIET * 2, path: qrPath(modules, QUIET) };
  }, [url]);
  return (
    <svg className="wp-qr" viewBox={`0 0 ${size} ${size}`} role="img" aria-label={`QR code for ${url}`} shapeRendering="crispEdges">
      <rect className="wp-qr__tile" width={size} height={size} />
      <path className="wp-qr__ink" d={path} />
    </svg>
  );
}
