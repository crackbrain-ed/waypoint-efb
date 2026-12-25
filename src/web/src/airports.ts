// Airports as the page shows them: the ICAO code big, its name and city small under or after it. The names come from
// the core (the shipped OurAirports file and what the plans said). A code the core doesn't know shows alone: never a
// guessed name. Names are asked for in one batch per moment and kept for the page's life.
import { useEffect, useState, useSyncExternalStore } from 'react';
import { request } from './answer.ts';

export interface AirportInfo {
  icao: string; iata: string | null; name: string | null; city: string | null; country: string | null;
  /** Where it lies, in degrees. Left out, both, when the core has no position for it. */
  lat?: number; lon?: number;
}

const ICAO = /^[A-Z]{4}$/;
export const isIcao = (code: string | null | undefined): code is string => !!code && ICAO.test(code);

/** The small line under a code: city, then name, without saying the same twice. Null when nothing is known. */
export function airportLine(a: AirportInfo | null | undefined): string | null {
  if (!a) return null;
  const name = a.name?.trim() || null;
  const city = a.city?.trim() || null;
  if (name && city && name.toLowerCase().includes(city.toLowerCase())) return name;
  return [city, name].filter(Boolean).join(' · ') || null;
}

/** The great circle between two airports in nautical miles, on the core's own globe. Null when either has no position. */
export function distanceNm(a: AirportInfo | null | undefined, b: AirportInfo | null | undefined): number | null {
  if (a?.lat === undefined || a.lon === undefined || b?.lat === undefined || b.lon === undefined) return null;
  const rad = Math.PI / 180;
  const h = Math.sin(((b.lat - a.lat) * rad) / 2) ** 2
    + Math.cos(a.lat * rad) * Math.cos(b.lat * rad) * Math.sin(((b.lon - a.lon) * rad) / 2) ** 2;
  return 2 * 3440.065 * Math.asin(Math.min(1, Math.sqrt(h)));
}

type Fetch = (codes: string[]) => Promise<Record<string, AirportInfo>>;
const fetchNames: Fetch = (codes) => request<Record<string, AirportInfo>>(`/api/airports/names?codes=${codes.join(',')}`);

/** The page's names, by code: undefined not asked yet, null asked and unknown. */
export class AirportNames {
  private known = new Map<string, AirportInfo | null>();
  private wanted = new Set<string>();
  private listeners = new Set<() => void>();
  private timer: ReturnType<typeof setTimeout> | null = null;
  private version = 0;
  private readonly fetch: Fetch;
  private readonly wait: number;
  constructor(fetch: Fetch = fetchNames, wait = 0) {
    this.fetch = fetch;
    this.wait = wait;
  }

  get(code: string | null | undefined): AirportInfo | null | undefined {
    if (!isIcao(code)) return null;
    if (!this.known.has(code)) this.ask(code);
    return this.known.get(code);
  }

  /** What is known of a code now, without asking: undefined when it was never answered. */
  held(code: string): AirportInfo | null | undefined { return this.known.get(code); }

  /** Names a code already learnt from somewhere the page holds (a search answer). */
  put(info: AirportInfo) {
    if (!isIcao(info.icao)) return;
    this.known.set(info.icao, info);
    this.changed();
  }

  subscribe = (listener: () => void) => {
    this.listeners.add(listener);
    return () => { this.listeners.delete(listener); };
  };
  snapshot = () => this.version;

  private changed() {
    this.version++;
    for (const l of this.listeners) l();
  }

  private ask(code: string) {
    if (this.wanted.has(code)) return;
    this.wanted.add(code);
    this.timer ??= setTimeout(() => void this.flush(), this.wait);
  }

  async flush() {
    this.timer = null;
    const codes = [...this.wanted].slice(0, 200);
    for (const c of codes) this.wanted.delete(c);
    // The core answers 200 at once: a long logbook's others go in the next batch.
    if (this.wanted.size) this.timer = setTimeout(() => void this.flush(), this.wait);
    if (!codes.length) return;
    try {
      const found = await this.fetch(codes);
      for (const c of codes) this.known.set(c, found[c] ?? null);
    } catch {
      // Not answered: asked again the next time a screen wants it.
      return;
    }
    this.changed();
  }
}

export const airportNames = new AirportNames();

/** The airport of a code, as far as the core knows it; re-renders once the name arrives. */
export function useAirport(code: string | null | undefined, names: AirportNames = airportNames): AirportInfo | null {
  useSyncExternalStore(names.subscribe, names.snapshot, names.snapshot);
  return names.get(code) ?? null;
}

/** Up to eight airports for what was typed. */
export const searchAirports = (q: string) => request<AirportInfo[]>(`/api/airports?q=${encodeURIComponent(q)}`);

/** One airport by its code: null when the directory does not know it. Rejects when nobody answered. */
export async function lookUpAirport(code: string): Promise<AirportInfo | null> {
  const held = airportNames.held(code);
  if (held !== undefined) return held;
  const found = (await fetchNames([code]))[code] ?? null;
  if (found) airportNames.put(found);
  return found;
}

/** What was found for a text. `at` is "waiting" while the list still is the one of the text before. */
export interface AirportSearch { list: AirportInfo[]; at: 'waiting' | 'found' | 'noAnswer' }

/** The suggestions for a box, a moment after typing stops; empty under two letters. */
export function useAirportSearch(typed: string, search: (q: string) => Promise<AirportInfo[]> = searchAirports, wait = 150): AirportSearch {
  const [found, setFound] = useState<{ q: string; list: AirportInfo[]; failed?: boolean }>({ q: '', list: [] });
  const q = typed.trim();
  useEffect(() => {
    if (q.length < 2) return undefined;
    let live = true;
    const timer = setTimeout(() => {
      search(q).then((list) => {
        if (!live) return;
        for (const a of list) airportNames.put(a);
        setFound({ q, list });
      }, () => { if (live) setFound({ q, list: [], failed: true }); });
    }, wait);
    return () => { live = false; clearTimeout(timer); };
  }, [q, search, wait]);
  if (q.length < 2) return { list: [], at: 'waiting' };
  return { list: found.list, at: found.q !== q ? 'waiting' : found.failed ? 'noAnswer' : 'found' };
}
