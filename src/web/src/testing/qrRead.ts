// The inverse of qrPath: the module matrix a drawn QR path stands for. A test helper: it proves what the code draws.

/** Rebuilds the matrix from `M{x} {y}h{n}v1h-{n}z` runs. `quiet` is the margin the path was drawn with. */
export function modulesFromPath(d: string, quiet = 4): boolean[][] {
  const runs = [...d.matchAll(/M(\d+) (\d+)h(\d+)v1h-\d+z/g)].map((m) => ({ x: Number(m[1]) - quiet, y: Number(m[2]) - quiet, n: Number(m[3]) }));
  const size = runs.length === 0 ? 0 : Math.max(...runs.map((r) => Math.max(r.y + 1, r.x + r.n)));
  const rows = Array.from({ length: size }, () => new Array<boolean>(size).fill(false));
  for (const r of runs) for (let i = 0; i < r.n; i++) rows[r.y]![r.x + i] = true;
  return rows;
}
