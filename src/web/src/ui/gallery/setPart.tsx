import { SelectBox, type SelectOption } from '../form/SelectBox.tsx';
import { nothing } from './bookParts.tsx';

/** The six choices of a set of flights, from data that was worked out once. The tests of the scenes that draw them hold them to the page. */
export interface PickersData {
  choose: string; any: string; find: string; searchFrom: number;
  list: Record<'close' | 'reading' | 'none' | 'most', string>;
  pickers: { key: string; label: string; chosen: SelectOption | null; options: SelectOption[] }[];
}
export const PickersPart = ({ choose, any, find, searchFrom, list, pickers }: PickersData) => (
  <div className="wl-page-insights-set__pickers" role="group" aria-label={choose} data-v="fs.pickers">
    {pickers.map(({ key, label, chosen, options }) => <SelectBox label={label} placeholder={any} value={chosen ?? undefined} chosen={chosen !== null} options={options} words={{ ...list, count: String }} search={options.length > searchFrom ? { hint: find } : undefined} press="fs.pick" onPick={nothing} key={key} />)}
  </div>
);
