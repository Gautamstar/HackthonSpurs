import type { ConfirmedHsCode } from "../data/hsStore";
import type { Passport } from "../data/types";
import { useLang } from "../i18n";
import { LogoIcon } from "./icons";
import "./PassportView.css";

interface PassportViewProps {
  passport: Passport;
  /** Labels of fields the manufacturer chose to share. Undefined shows every field. */
  shared?: ReadonlySet<string>;
  showLots?: boolean;
  hsCodes?: ConfirmedHsCode[];
}

/** Render the supplied passport and optionally limit fields to shared labels or omit lot details. */
export function PassportView({ passport, shared, showLots = true, hsCodes = [] }: PassportViewProps) {
  const { lang, t } = useLang();
  const fields = passport.fields.filter((f) => !shared || shared.has(f.label));

  return (
    <article className="pp" lang={lang}>
      <header className="pp__head">
        <div className="pp__brand">
          <LogoIcon size={16} />
          <span>{passport.manufacturer}</span>
        </div>
        <h1 className="pp__name">{passport.name}</h1>
        <div className="pp__id">
          {t("pp.dppFor")} <span className="mono">{passport.productId}</span>
        </div>
      </header>

      {hsCodes.length > 0 && (
        <section className="pp__section" aria-labelledby="pp-hs">
          <h2 id="pp-hs">{t("pp.hsHeading")}</h2>
          <p className="pp__note">{t("pp.hsPrivate")}</p>
          <dl className="pp__fields">
            {hsCodes.map((h) => (
              <div key={h.key} className="pp__field">
                <dt>{t("pp.hsCodeFor", h.productId)}</dt>
                <dd>
                  <span className="pp__value mono">{h.code}</span>
                  <span className="small">{h.description}</span>
                  <span className="stamp pp__status pp__status--verified">
                    {t("hs.verified")} · {h.relation}
                  </span>
                  {h.documentId && h.sourceName ? (
                    <a className="pp__source" href={`#/documents/${encodeURIComponent(h.documentId)}`}>
                      {t("passportView.source")} {h.sourceName}{h.locator ? `, ${h.locator}` : ""} →
                    </a>
                  ) : null}
                </dd>
              </div>
            ))}
          </dl>
        </section>
      )}

      <section className="pp__section" aria-labelledby="pp-fields">
        <h2 id="pp-fields">{t("pp.productData")}</h2>
        {fields.length === 0 ? (
          <p className="pp__empty">{t("pp.noFields")}</p>
        ) : (
          <dl className="pp__fields">
            {fields.map((f) => (
              <div key={f.label} className="pp__field">
                <dt>{f.label}</dt>
                <dd>
                  <span className={f.status === "missing" ? "pp__value pp__value--missing" : "pp__value"}>
                    {f.value}
                  </span>
                  <span className={`stamp pp__status pp__status--${f.status}`}>
                    {t(`pp.status.${f.status}`)}
                  </span>
                  {f.source ? (
                    <span className="pp__source">
                      {t("passportView.source")} {f.source.file}, {f.source.where}
                    </span>
                  ) : null}
                </dd>
              </div>
            ))}
          </dl>
        )}
      </section>

      {showLots ? (
        <section className="pp__section" aria-labelledby="pp-lots">
          <h2 id="pp-lots">{t("pp.lots")}</h2>
          <p className="pp__note">{passport.allocationNote}</p>
          <table className="pp__lots">
            <thead>
              <tr>
                <th scope="col">{t("pp.lot")}</th>
                <th scope="col" className="num">{t("pp.recycled")}</th>
                <th scope="col" className="num">{t("passportView.kgCOEKg")}</th>
                <th scope="col">{t("pp.castIn")}</th>
              </tr>
            </thead>
            <tbody>
              {passport.lots.map((l) => (
                <tr key={l.lot}>
                  <th scope="row">
                    <span className="pp__lot-id mono">{l.lot}</span>
                    <span className="pp__lot-form">{l.form}</span>
                    <span className="pp__source">
                      {l.source.file}, {l.source.where}
                    </span>
                  </th>
                  <td className="num">
                    {l.recycledPct === undefined ? <span className="pp__unknown">{t("pp.notReported")}</span> : `${l.recycledPct}%`}
                  </td>
                  <td className="num">
                    {l.co2PerKg === undefined ? <span className="pp__unknown">{t("pp.notReported")}</span> : l.co2PerKg.toFixed(1)}
                  </td>
                  <td>{l.castingCountry ?? <span className="pp__unknown">{t("pp.notReported")}</span>}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </section>
      ) : null}

      <footer className="pp__foot">{t("pp.footer")}</footer>
    </article>
  );
}
