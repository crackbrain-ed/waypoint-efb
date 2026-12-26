// The states a control has only while the mouse, a finger or the keyboard is on it, drawn without any of them: beside each rule of the
// style for that state stands the same rule for what lies in a scene that asks for it. The order and the layer stay as they are.
export type Held = 'hover' | 'pressed' | 'focus';
export const HELD: Record<Held, { state: string; what: string }> = {
  hover: { state: ':hover', what: '*' }, pressed: { state: ':active', what: '*' },
  focus: { state: ':focus-visible', what: ':is(button, a, input, select, textarea, [tabindex="0"])' },
};
/** As strong as the state itself, so that the same rule wins. What opens lies at the end of the page. */
const within = (held: Held) => `:where([data-g-held="${held}"] ${HELD[held].what}, body:has([data-g-held="${held}"]) > .wl-root ${HELD[held].what}):not(.g-none)`;
export const heldRule = (selector: string, held: Held) => selector.replaceAll(HELD[held].state, within(held));

type Grouping = { cssRules: CSSRuleList; insertRule: (rule: string, at: number) => number };
const all: Record<Held, string[]> = { hover: [], pressed: [], focus: [] };
let done = false;
/** Once for the page. */
export function holdStates() {
  if (done) return;
  done = true;
  const go = (group: Grouping) => {
    for (let i = group.cssRules.length - 1; i >= 0; i--) {
      const rule = group.cssRules[i] as CSSStyleRule & Partial<Grouping> & { styleSheet?: CSSStyleSheet };
      if (rule.styleSheet) go(rule.styleSheet);
      else if (rule.selectorText) for (const held of Object.keys(HELD) as Held[]) {
        if (!rule.selectorText.includes(HELD[held].state)) continue;
        all[held].push(rule.selectorText);
        group.insertRule(`${heldRule(rule.selectorText, held)} { ${rule.style.cssText} }`, i + 1);
      } else if (rule.cssRules) go(rule as unknown as Grouping);
    }
  };
  for (const sheet of document.styleSheets) go(sheet as unknown as Grouping);
}
/** The rules of a block for a state that nothing in the scene shows. */
export const unseen = (held: Held, block: string) => all[held].flatMap((list) => list.split(/,(?![^(]*\))/).map((one) => one.trim()))
  .filter((one) => one.includes(HELD[held].state) && new RegExp(`\\.${block}(?![a-z]|-[a-z])`).test(one) && !document.querySelector(heldRule(one, held)));
