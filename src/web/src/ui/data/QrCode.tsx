import { useMemo } from 'react';
import { qrModules, qrPath } from '../lib/qr.ts';

/** The light margin a camera needs, in modules, and how large one module is drawn. */
const QUIET = 4, MODULE = 6;

/** An address for a phone's camera, dark on white in every theme. The address stands beside it in words too. */
export function QrCode({ text, label }: { text: string; label: string }) {
  const code = useMemo(() => {
    if (!text) return null;
    const modules = qrModules(text);
    return { size: modules.length + QUIET * 2, path: qrPath(modules, QUIET) };
  }, [text]);
  return code && (
    <span className="wl-qr-code">
      <svg className="wl-qr-code__code" width={code.size * MODULE} height={code.size * MODULE} viewBox={`0 0 ${code.size} ${code.size}`} shapeRendering="crispEdges" role="img" aria-label={label}><path d={code.path} /></svg>
    </span>
  );
}
