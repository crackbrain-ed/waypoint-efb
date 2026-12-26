import { atEdge } from '../lib/letters.ts';

export interface WhereToProps {
  /** What stands before the field: "XEXA to". */
  before: string;
  /** In the empty field: "where?". */
  hint: string;
  /** The field's name, for who can't see it. */
  label: string;
  wire?: string;
  press: string;
  /** What stands in the field. The page holds it, so that what it does and what the field shows are one. */
  value: string;
  /** Four letters are there, or one of the airports beside the field was pressed (`offered`). Nothing else is ever given. */
  onCode: (code: string, offered: boolean) => void;
  /** It is changed again, and has fewer letters. */
  onChange: (typed: string) => void;
  /** Airports that can be taken with one press. */
  ideas?: { label: string; codes: readonly string[]; wire?: string; name: (code: string) => string };
}

/** An airport's code, or the beginning of one. Anything else is not even written. */
const CODE = /^[A-Z]{0,4}$/, LETTERS = 4;
/** The route in large, with the field for where to in its place. It takes the four letters of an airport's code. */
export function WhereTo({ before, hint, label, wire, press, value, onCode, onChange, ideas }: WhereToProps) {
  const type = (typed: string) => {
    const now = typed.trim().toUpperCase();
    if (now === value || !CODE.test(now)) return;
    if (now.length === LETTERS) onCode(now, false);
    else onChange(now);
  };
  return (
    <div className="wl-where-to">
      <label className="wl-where-to__route" data-align="lead" style={{ ...atEdge(before), marginRight: atEdge(before).left }}>
        {before}{' '}
        <input className="wl-where-to__field" type="text" autoComplete="off" autoCapitalize="characters" spellCheck={false} placeholder={hint} aria-label={label} data-v={wire} data-press={press} value={value} onChange={(e) => type(e.target.value)} />
      </label>
      {ideas && ideas.codes.length > 0 && (
        <div className="wl-where-to__ideas" role="group" aria-label={ideas.label} data-v={ideas.wire}>
          <span className="wl-where-to__label">{ideas.label}</span>
          <span className="wl-where-to__codes">{ideas.codes.map((code) => <button type="button" className="wl-where-to__idea" key={code} data-press={press} aria-label={ideas.name(code)} onClick={() => onCode(code, true)}>{code}</button>)}</span>
        </div>
      )}
    </div>
  );
}
