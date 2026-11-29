import { t as msg, type MessageKey } from "../i18n/messages";
import { useState } from "react";
import { resetSettings, updateSettings, useActivityLog, useSettings } from "../data/settings";
import type { Passport } from "../data/types";
import { ActivityLog } from "./ActivityLog";
import { AppearanceSettings } from "./AppearanceSettings";
import "./Settings.css";

type Tab = "review" | "sharing" | "appearance" | "log";

const THRESHOLDS: { value: number; label: MessageKey }[] = [
  { value: 0, label: "settings.off" },
  { value: 0.9, label: "settings.90OrHigher" },
  { value: 0.95, label: "settings.95OrHigher" },
  { value: 0.98, label: "settings.98OrHigher" },
];

const DAYS: { value: number; label: MessageKey }[] = [
  { value: 30, label: "buyerAccess.30Days" },
  { value: 90, label: "buyerAccess.90Days" },
  { value: 365, label: "buyerAccess.1Year" },
];

export function Row({ label, help, children }: { label: string; help: string; children: React.ReactNode }) {
  return (
    <div className="st__row">
      <div className="st__row-text">
        <div className="strong">{label}</div>
        <p className="muted small">{help}</p>
      </div>
      <div className="st__row-control">{children}</div>
    </div>
  );
}

export function Settings({ passport, canManage }: { passport: Passport; canManage: boolean }) {
  const s = useSettings();
  const log = useActivityLog();
  const [tab, setTab] = useState<Tab>(canManage ? "review" : "appearance");

  const shareable = passport.fields.filter((f) => f.status === "verified" || f.status === "missing");
  const sharedNow = s.defaultShared ?? shareable.map((f) => f.label);
  const toggleField = (label: string, on: boolean) => {
    const next = on ? [...sharedNow, label] : sharedNow.filter((l) => l !== label);
    updateSettings({ defaultShared: next }, msg("settings.1ByDefault", on ? msg("activity.startSharing") : msg("activity.stopSharing"), label));
  };

  const allTabs: { id: Tab; label: string; count?: number }[] = [
    { id: "review", label: msg("settings.reviewRules") },
    { id: "sharing", label: msg("settings.sharingDefaults") },
    { id: "appearance", label: msg("settings.appearance") },
    { id: "log", label: msg("settings.activityLog"), count: log.length },
  ];
  const tabs = allTabs.filter((t) => canManage || t.id === "appearance" || t.id === "log");

  return (
    <div className="st">
      <div className="st__head">
        <h1>{msg("settings.settings")}</h1>
        <p className="muted">{msg("settings.changesSaveAsYouMakeThemAnd")}</p>
      </div>

      <div className="st__tabs" role="tablist" aria-label={msg("settings.settingsSections")}>
        {tabs.map((t) => (
          <button
            key={t.id}
            type="button"
            role="tab"
            id={`st-tab-${t.id}`}
            aria-selected={tab === t.id}
            aria-controls={`st-panel-${t.id}`}
            className="st__tab"
            onClick={() => setTab(t.id)}
          >
            {t.id === "review" || t.id === "sharing" ? msg("hybrid.demoTab", t.label) : t.label}
            {t.count ? <span className="st__count">{t.count}</span> : null}
          </button>
        ))}
      </div>

      <section className="panel panel--flush" role="tabpanel" id={`st-panel-${tab}`} aria-labelledby={`st-tab-${tab}`}>
        {tab === "review" ? (
          <>
            <p className="notice">{msg("receiptReview.fixtureRules")}</p>
            <Row
              label={msg("settings.oneClickApprove")}
              help={msg("settings.theReviewQueueOffersToApproveEvery")}
            >
              <fieldset className="st__radios">
                <legend className="visually-hidden">{msg("settings.oneClickApproveThreshold")}</legend>
                {THRESHOLDS.map((t) => (
                  <label key={t.value}>
                    <input
                      type="radio"
                      name="threshold"
                      checked={s.autoApproveAt === t.value}
                      onChange={() => updateSettings({ autoApproveAt: t.value }, msg("settings.oneClickApproveSetTo", msg(t.label).toLowerCase()))}
                    />
                    {msg(t.label)}
                  </label>
                ))}
              </fieldset>
            </Row>
            <Row
              label={msg("settings.secondReviewerForCorrections")}
              help={msg("settings.aCorrectedValueStaysOpenUntilA")}
            >
              <label className="st__check">
                <input
                  type="checkbox"
                  checked={s.secondReviewer}
                  onChange={(e) =>
                    updateSettings({ secondReviewer: e.target.checked }, msg("settings.secondReviewerForCorrectionsTurned", e.target.checked ? msg("activity.enabled") : msg("activity.disabled")))
                  }
                />
                {msg("settings.requireASecondReviewer")}
              </label>
            </Row>
          </>
        ) : tab === "appearance" ? (
          <AppearanceSettings Row={Row} />
        ) : tab === "sharing" ? (
          <>
            <Row
              label={msg("settings.fieldsSharedByDefault")}
              help={msg("settings.switchedOnWhenYouOpenAPassport")}
            >
              <div className="st__checks">
                {shareable.map((f) => (
                  <label key={f.label} className="st__check">
                    <input type="checkbox" checked={sharedNow.includes(f.label)} onChange={(e) => toggleField(f.label, e.target.checked)} />
                    {f.label}
                  </label>
                ))}
              </div>
            </Row>
            <Row label={msg("settings.lotAllocation")} help={msg("settings.showBuyersWhichHeatsAndLotsWent")}>
              <label className="st__check">
                <input
                  type="checkbox"
                  checked={s.defaultShowLots}
                  onChange={(e) => updateSettings({ defaultShowLots: e.target.checked }, msg("settings.lotAllocationByDefault", e.target.checked ? msg("activity.shared") : msg("activity.hidden")))}
                />
                {msg("settings.shareLotAllocation")}
              </label>
            </Row>
            <Row label={msg("settings.buyerAccessLength")} help={msg("settings.howLongANewBuyerLinkWorks")}>
              <select
                className="st__select"
                aria-label={msg("settings.buyerAccessLength")}
                value={s.defaultAccessDays}
                onChange={(e) => {
                  const d = DAYS.find((x) => x.value === Number(e.target.value));
                  updateSettings({ defaultAccessDays: Number(e.target.value) }, msg("settings.buyerAccessLengthSetTo", d ? msg(d.label) : e.target.value));
                }}
              >
                {DAYS.map((d) => (
                  <option key={d.value} value={d.value}>{msg(d.label)}</option>
                ))}
              </select>
            </Row>
          </>
        ) : (
          <ActivityLog entries={log} />
        )}
      </section>

      {canManage && tab !== "log" ? (
        <div>
          <button type="button" className="btn btn--ghost" onClick={resetSettings}>{msg("settings.restoreDefaults")}</button>
        </div>
      ) : null}
    </div>
  );
}
