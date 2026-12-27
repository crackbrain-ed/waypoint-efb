// The six choices of a set of flights. On Flights nothing is chosen and the first choice opens a set; on the page of a set each changes its own condition.
import { list, PICKERS_FROM, pickersOf, SEARCH_FROM, valueOf, words, type Conditions, type SetKey } from '../../stage/insights/set.ts';
import type { Insights } from '../../state.ts';
import { SelectBox } from '../../ui/form/SelectBox.tsx';

export function SetPickers({ conditions, view, onPick }: { conditions: Conditions; view: Insights; onPick: (key: SetKey, value: string | null) => void }) {
  if (view.logbook.length < PICKERS_FROM) return null;
  return (
    <div className="wl-page-insights-set__pickers" role="group" aria-label={words.choose} data-v="fs.pickers">
      {pickersOf(conditions, view).map(({ key, label, chosen, options }) => (
        <SelectBox label={label} placeholder={words.any} value={chosen ?? undefined} chosen={chosen !== null} options={options} words={list} search={options.length > SEARCH_FROM ? { hint: words.find } : undefined}
          press="fs.pick" onPick={(id) => onPick(key, valueOf(id))} key={key} />
      ))}
    </div>
  );
}
