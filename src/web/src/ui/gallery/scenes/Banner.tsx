import { Banner } from '../../shell/Banner.tsx';

const action = (text: string) => ({ text, press: text, onPress: () => {} });

export default function Scene() {
  return (
    <div style={{ display: 'grid', gap: 32 }}>
      <Banner icon="refresh" text="The new version is ready." actions={[action('Restart now')]} />
      <Banner tone="caution" icon="needs-you" text="The last backup failed." actions={[action('Try again'), action('Later')]} />
      <Banner icon="info" text="An app was changed." />
      <Banner tone="caution" icon="needs-you" text="The last backup failed: the folder on the other drive, where every flight of this year is kept, can't be written to any more." actions={[action('Choose another folder')]} />
    </div>
  );
}

/** An app's name may be the name of its file, with no place to break. */
const UNCUT = `${'ExampleTrackerForEveryAircraft'.repeat(2)} 1.4.2 is out.`;

/** The words are whole and a press never leaves the window, with a long name too. */
export function check(): string[] {
  const wrong: string[] = [];
  for (const banner of document.querySelectorAll<HTMLElement>('.wl-banner')) {
    if (banner.scrollWidth > innerWidth) wrong.push(`"${banner.textContent}" is too wide`);
    const text = banner.querySelector<HTMLElement>('.wl-banner__text')!;
    if (text.clientWidth < 120) wrong.push(`"${text.textContent}" has ${text.clientWidth} px`);
    // Put back before the picture is taken.
    const said = text.querySelector('[role="status"]')!.firstChild as Text, was = said.data;
    said.data = UNCUT;
    if (text.scrollWidth > text.clientWidth + 1 || document.documentElement.scrollWidth > innerWidth) wrong.push(`a long name runs out of its line: ${text.scrollWidth} px in ${text.clientWidth}`);
    said.data = was;
  }
  return wrong;
}
