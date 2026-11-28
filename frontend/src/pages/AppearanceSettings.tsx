import { t as msg, type MessageKey } from "../i18n/messages";
import type { ReactNode } from "react";
import { mainNav } from "../components/nav";
import { updateSettings, useSettings, type Density, type ThemeChoice } from "../data/settings";

type RowProps = { label: string; help: string; children: ReactNode };

const THEMES: { value: ThemeChoice; label: MessageKey }[] = [
  { value: "system", label: "appearanceSettings.matchMySystem" },
  { value: "light", label: "appearanceSettings.light" },
  { value: "dark", label: "appearanceSettings.dark" },
];

const DENSITIES: { value: Density; label: MessageKey; help: MessageKey }[] = [
  { value: "comfortable", label: "appearanceSettings.comfortable", help: "appearanceSettings.moreSpaceBetweenRows" },
  { value: "compact", label: "appearanceSettings.compact", help: "appearanceSettings.moreRowsOnScreen" },
];

function Radios<T extends string>({
  name,
  legend,
  options,
  value,
  onChange,
}: {
  name: string;
  legend: string;
  options: { value: T; label: MessageKey; help?: MessageKey }[];
  value: T;
  onChange: (v: T, label: string) => void;
}) {
  return (
    <fieldset className="st__radios">
      <legend className="visually-hidden">{legend}</legend>
      {options.map((o) => (
        <label key={o.value}>
          <input type="radio" name={name} checked={value === o.value} onChange={() => onChange(o.value, msg(o.label))} />
          <span>
            {msg(o.label)}
            {o.help ? <span className="muted small st__opt-help">{msg(o.help)}</span> : null}
          </span>
        </label>
      ))}
    </fieldset>
  );
}

export function AppearanceSettings({ Row }: { Row: (p: RowProps) => ReactNode }) {
  const s = useSettings();
  return (
    <>
      <Row label={msg("appearanceSettings.theme")} help={msg("appearanceSettings.matchMySystemFollowsYourComputerS")}>
        <Radios
          name="theme"
          legend={msg("appearanceSettings.theme")}
          options={THEMES}
          value={s.theme}
          onChange={(v, label) => updateSettings({ theme: v }, msg("appearanceSettings.themeSetTo", label.toLowerCase()))}
        />
      </Row>
      <Row label={msg("appearanceSettings.density")} help={msg("appearanceSettings.compactTightensTablesReviewFieldsAndPanels")}>
        <Radios
          name="density"
          legend={msg("appearanceSettings.density")}
          options={DENSITIES}
          value={s.density}
          onChange={(v, label) => updateSettings({ density: v }, msg("appearanceSettings.densitySetTo", label.toLowerCase()))}
        />
      </Row>
      <Row label={msg("appearanceSettings.startPage")} help={msg("appearanceSettings.theScreenOriginVaultOpensOnWhen")}>
        <select
          className="st__select"
          aria-label={msg("appearanceSettings.startPage")}
          value={s.startPage}
          onChange={(e) => {
            const item = mainNav.find((n) => n.id === e.target.value);
            if (item) updateSettings({ startPage: item.id }, msg("appearanceSettings.startPageSetTo", msg(item.label)));
          }}
        >
          {mainNav.map((n) => (
            <option key={n.id} value={n.id}>{msg(n.label)}</option>
          ))}
        </select>
      </Row>
    </>
  );
}
