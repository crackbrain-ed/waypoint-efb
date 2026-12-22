import { useCallback, useContext, useEffect, useRef, useState, type ReactNode } from 'react';
import type { SetupPost } from '../answer.ts';
import type { SetupView, Snapshot, WallpaperTint } from '../state.ts';
import { useOwnPictures } from '../useOwnPictures.ts';
import { ACCEPT, prepare } from '../wallpaperFile.ts';
import { Icon } from './Icon.tsx';
import { LockContext } from './LockButton.tsx';
import { PcRow } from './PcOnly.tsx';
import { SwitchRow } from './Rows.tsx';
import { shippedWallpapers, WallpaperContext } from './Wallpaper.tsx';

const tints: [WallpaperTint, string][] = [['theme', 'Theme'], ['blue', 'Blue'], ['green', 'Green'], ['amber', 'Amber'], ['violet', 'Violet']];
const MAX_OWN = 6;

function Thumb({ name, chosen, disabled, press, children }: {
  name: string; chosen: boolean; disabled: boolean; press: () => void; children?: ReactNode;
}) {
  return (
    <button type="button" className="wp-wall__thumb" aria-pressed={chosen} disabled={disabled} onClick={press}>
      <span className="wp-wall__picture">{children}</span>
      <span className="wp-wall__name">{name}</span>
      {chosen && <span className="wp-wall__check"><Icon name="check" /></span>}
    </button>
  );
}

/** "Wallpaper": the picture behind every screen, its tint, and the pilot's own pictures. */
export function WallpaperCard({ view, snapshot, busy, post, thumb }: {
  view: SetupView; snapshot: Snapshot; busy: boolean; post: (...what: SetupPost) => Promise<SetupView | null>;
  thumb: (id: string) => Promise<Blob | null>;
}) {
  const { picture, strength, tint, plainInFlight, showAircraft, own, panelOpacity, showTips, reduceMotion } = view.wallpaper;
  const [panels, setPanels] = useState<number | null>(null);
  const shownPanels = panels ?? panelOpacity;
  const isOwn = picture !== null && own.includes(picture);
  const { here } = useContext(LockContext);
  const { preview, setPreview } = useContext(WallpaperContext);
  const thumbs = useOwnPictures(Object.fromEntries(own.map((id) => [id, '1'])), thumb);
  const [refused, setRefused] = useState<string | null>(null);
  const [preparing, setPreparing] = useState(false);
  const file = useRef<HTMLInputElement>(null);

  // The value released or keyed and not posted yet, and whether the slider is being moved.
  const marked = useRef<number | null>(null);
  const moving = useRef(false);
  const [marks, setMarks] = useState(0);
  // The DOM's own change (a release, a key press): React's onChange is the input event.
  const slider = useCallback((input: HTMLInputElement | null) => {
    if (!input) return;
    const release = () => {
      moving.current = false;
      marked.current = Number(input.value);
      setMarks((n) => n + 1);
    };
    input.addEventListener('change', release);
    return () => input.removeEventListener('change', release);
  }, []);
  // The newest released value, once no other write is under way: a post with an old version would be refused.
  useEffect(() => {
    if (busy || marked.current === null) return;
    const value = marked.current;
    marked.current = null;
    void post('wallpaper', { strength: value }).then((answer) => {
      if (answer) return;
      marked.current = null;
      moving.current = false;
      setPreview(null);
    });
  }, [marks, busy]);
  // Over once the core shows what was previewed; never mid-drag, or with a value still to be saved.
  const stored = snapshot.wallpaper?.strength;
  useEffect(() => {
    if (preview !== null && stored === preview && !busy && !moving.current && marked.current === null) setPreview(null);
  }, [stored, busy, marks, preview]);
  useEffect(() => () => setPreview(null), []);

  const picked = __TABLET__ ? undefined : async () => {
    const input = file.current!;
    const chosen = input.files?.[0];
    // Emptied at once, so the same file can be picked again.
    input.value = '';
    if (!chosen) return;
    setRefused(null);
    setPreparing(true);
    try {
      await post('wallpapers/add', await prepare(chosen));
    } catch (e) {
      setRefused((e as Error).message);
    } finally {
      setPreparing(false);
    }
  };

  const full = own.length >= MAX_OWN;
  const shownStrength = preview ?? strength;
  /** The panels value is posted on release; a refusal puts the stored value back. */
  const keyed = useRef<ReturnType<typeof setTimeout> | null>(null);
  const commitPanels = async (value: number | null = panels) => {
    if (keyed.current) { clearTimeout(keyed.current); keyed.current = null; }
    if (value === null || value === panelOpacity) { setPanels(null); return; }
    const answer = await post('wallpaper', { panelOpacity: value });
    // A refusal (null) puts the stored value back; an answer is shown by the core's own value.
    if (!answer) setPanels(null);
  };
  // While the slider holds a value that is not stored yet, the page's panels show it (the live preview).
  // The preview ends on the core's latest value, not the one from before the drag: the page may have taken the new one already.
  const latestPanels = useRef(panelOpacity);
  latestPanels.current = panelOpacity;
  useEffect(() => {
    if (panels === null) return;
    const root = document.documentElement;
    const before = root.style.getPropertyValue('--panel-opacity');
    root.style.setProperty('--panel-opacity', `${panels}%`);
    return () => { if (before) root.style.setProperty('--panel-opacity', `${latestPanels.current}%`); else root.style.removeProperty('--panel-opacity'); };
  }, [panels]);
  // Once the core shows the value that was posted, the slider follows the core again.
  useEffect(() => { if (panels !== null && panels === panelOpacity) setPanels(null); }, [panelOpacity, panels]);
  // A key step is posted after a short rest, not on every arrow.
  const keyRest = (value: number) => {
    if (keyed.current) clearTimeout(keyed.current);
    keyed.current = setTimeout(() => void commitPanels(value), 600);
  };
  useEffect(() => () => { if (keyed.current) clearTimeout(keyed.current); }, []);

  return (
    <section className="wp-card wp-card--compact" aria-label="Wallpaper">
      <h2 className="wp-card__title">Wallpaper</h2>
      <div className="wp-wall__grid">
        <Thumb name="None" chosen={picture === null} disabled={busy} press={() => void post('wallpaper', { picture: 'none' })} />
        {shippedWallpapers.map((w) => (
          <Thumb key={w.id} name={w.name} chosen={picture === w.id} disabled={busy} press={() => void post('wallpaper', { picture: w.id })}>
            <img alt="" src={w.src} />
          </Thumb>
        ))}
        {own.map((id, i) => (
          <div className="wp-wall__own" key={id}>
            <Thumb name={`Your picture ${i + 1}`} chosen={picture === id} disabled={busy} press={() => void post('wallpaper', { picture: id })}>
              {thumbs[id] && <img alt="" src={thumbs[id]} />}
            </Thumb>
            <button type="button" className="wp-button wp-button--ghost wp-button--sm" aria-label={`Remove Your picture ${i + 1}`} disabled={busy}
              onClick={() => void post('wallpapers/remove', { id })}>Remove</button>
          </div>
        ))}
        {__TABLET__ || here === 'device' ? null : (
          <>
            <Thumb name="Add your own" chosen={false} disabled={busy || preparing || full} press={() => file.current!.click()} />
            <input type="file" ref={file} accept={ACCEPT} hidden onChange={() => void picked!()} />
          </>
        )}
      </div>
      {__TABLET__ ? <PcRow icon="plus" title="Add your own pictures" /> : here === 'device' && <p className="wp-field__help">Add your own pictures on the PC.</p>}
      {full && <p className="wp-field__help">You have six pictures. Remove one to add another.</p>}
      {refused && <p className="wp-field__error wp-wall__refused" role="alert">{refused}</p>}
      {picture !== null && (
        <>
          <div className="wp-field">
            <label className="wp-field__label" htmlFor="wallpaper-strength">Tint strength</label>
            <div className="wp-wall__strength">
              <input type="range" id="wallpaper-strength" className="wp-wall__range" ref={slider} min={0} max={90} step={1} value={shownStrength}
                aria-valuetext={`${shownStrength} %`}
                onChange={(e) => { moving.current = true; setPreview(Number(e.target.value)); }} />
              <span className="wp-wall__value">{shownStrength} %</span>
            </div>
          </div>
          <div className="wp-segmented wp-wall__tints" role="radiogroup" aria-label="Tint colour">
            {tints.map(([value, name]) => (
              <button type="button" key={value} className="wp-segmented__item" role="radio" aria-checked={tint === value} disabled={busy}
                onClick={() => void post('wallpaper', { tint: value })}>
                <span className="wp-wall__swatch" data-tint={value} aria-hidden="true" />{name}
              </button>
            ))}
          </div>
          <div className="wp-setting wp-setting--stack">
            <label className="wp-field__label" htmlFor="wallpaper-panels">Panels over the wallpaper</label>
            <div className="wp-range-field">
              <input type="range" id="wallpaper-panels" className="wp-range" data-panel-opacity min={70} max={100} step={5} value={shownPanels}
                aria-label="Panels over the wallpaper, solid in percent" aria-valuetext={`${shownPanels} %`} disabled={busy}
                onChange={(e) => setPanels(Number(e.target.value))}
                onPointerUp={() => void commitPanels()} onKeyUp={(e) => keyRest(Number((e.target as HTMLInputElement).value))} onBlur={() => void commitPanels()} />
              <output className="wp-range-field__value" htmlFor="wallpaper-panels">{shownPanels}%</output>
            </div>
            <p className="wp-field__help">How much of the picture shows through the cards, lists and bars. Text stays readable down to 70 %.</p>
            <div className="wp-panel-preview" style={{ '--panel-opacity': `${shownPanels}%` } as React.CSSProperties} aria-hidden="true">
              {picture && shippedWallpapers.find((w) => w.id === picture) && <img alt="" src={shippedWallpapers.find((w) => w.id === picture)!.src} />}
              <div className="wp-panel-preview__card"><b>{shownPanels}%</b>solid</div>
            </div>
          </div>
          <SwitchRow icon="plane" title="Show my aircraft on the wallpaper" on={showAircraft} busy={busy}
            note={isOwn ? 'Your own pictures never carry an aircraft' : undefined}
            toggle={(on) => void post('wallpaper', { showAircraft: on })} />
          <SwitchRow icon="monitor" title="Plain background in flight" on={plainInFlight} busy={busy}
            toggle={(on) => void post('wallpaper', { plainInFlight: on })} />
          {plainInFlight && !snapshot.wallpaper && <p className="wp-field__help">Plain now: your flight is between off blocks and on blocks.</p>}
        </>
      )}
      <SwitchRow icon="info" title="Show tips" note="The small i marks and the one-line hints. The line under each place's name stays." on={showTips} busy={busy} toggle={(on) => void post('wallpaper', { showTips: on })} />
      <SwitchRow icon="pause" title="Reduce movement" note="Shows the same states without anything moving. Windows' own setting counts too."
        on={reduceMotion} busy={busy} toggle={(on) => void post('wallpaper', { reduceMotion: on })} />
      <SwitchRow icon="external" title="Show the Charts button" note="Opens tonight's route in Navigraph Charts, in your browser. Needs your own Navigraph account."
        on={!!view.chartsButton} busy={busy} toggle={(on) => void post('charts', { on })} />
    </section>
  );
}
