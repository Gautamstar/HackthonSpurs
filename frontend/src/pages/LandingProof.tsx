import { t } from "../i18n/messages";

/**
 * A supplier certificate as a reviewer sees it: the line a finding was read from is marked, and a
 * note beside it says what is wrong and what to do. The supplier and its details are invented.
 */
export function LandingProof() {
  return (
    <figure className="specimen" aria-label={t("landing.proofAria")}>
      <div className="specimen__sheet">
        <p className="specimen__issuer">Registrar Example Inc.</p>
        <p className="specimen__doc">Certificate of registration</p>
        <p className="specimen__org">Northgate Alloys Ltd.<span>Hamilton, Ontario</span></p>
        <dl className="specimen__lines">
          <div><dt>Standard</dt><dd>ISO 9001:2015</dd></div>
          <div><dt>Scope</dt><dd>Extrusion and finishing of aluminium profiles</dd></div>
          <div><dt>Certificate no.</dt><dd>NGA-QMS-0412</dd></div>
          <div><dt>Valid from</dt><dd>2023-01-01</dd></div>
          <div className="specimen__hit">
            <dt>Valid until</dt>
            <dd><mark>2025-12-31</mark></dd>
            {/* The reviewer's note hangs off the marked line, in the page margin. */}
            <dd className="specimen__note">
              <strong>{t("landing.proofTitle")}</strong>
              <span>{t("landing.proofBody")}</span>
              <span className="specimen__status">{t("landing.proofStatus")}</span>
            </dd>
          </div>
        </dl>
        <p className="specimen__page">Page 1 of 1</p>
      </div>
      <figcaption className="specimen__credit">{t("landing.proofCaption")}</figcaption>
    </figure>
  );
}
