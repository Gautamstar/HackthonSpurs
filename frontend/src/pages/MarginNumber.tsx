import { useState } from "react";

/** A labelled number box that keeps what is typed and reports it only when it is a usable amount. */
export function MarginNumber({ label, initial, onChange }: {
  label: string; initial: string; onChange: (value: number | undefined) => void;
}) {
  const [text, setText] = useState(initial);
  return (
    <label className="margin__field">
      {label}
      <input type="number" inputMode="decimal" min="0" step="any" value={text}
        onChange={(e) => {
          setText(e.target.value);
          const n = Number(e.target.value);
          onChange(e.target.value.trim() && Number.isFinite(n) && n >= 0 ? n : undefined);
        }} />
    </label>
  );
}
