import type { MoneyItem } from "../data/intake/money";
import { sourceHref } from "../data/sourceHref";
import { decimal } from "../i18n/number";
import { t as msg } from "../i18n/messages";

const money = (amount: number, currency: string) => `${currency} ${decimal(amount, 2)}`;

/** The heading, explanation and next step for one amount. */
function wording(m: MoneyItem) {
  if (m.kind === "duplicate") {
    return {
      title: msg("money.duplicateTitle", m.vendor),
      body: `${msg("money.duplicateBody", m.invoice, m.replacement)} ${msg(m.credit ? "money.creditShown" : "money.creditNotShown")}`,
      next: msg("money.duplicateNext", m.vendor),
    };
  }
  const fee = m.fee === undefined ? msg("money.feeUnknown")
    : msg("money.feeKnown", money(m.fee, m.currency), money(m.amount - m.fee, m.currency));
  return { title: msg("money.surtaxTitle", m.rate), body: `${msg("money.surtaxBody")} ${fee}`, next: msg("money.surtaxNext") };
}

/** Cash the uploads suggest could come back. Each amount is a lead for a person to confirm. */
export function MoneyAtStake({ items }: { items: MoneyItem[] }) {
  if (!items.length) return null;
  return (
    <section className="panel pr__panel" aria-labelledby="pr-money">
      <h2 id="pr-money">{msg("money.found")}</h2>
      <p className="muted small">{msg("money.intro")}</p>
      <ul className="pr__list">
        {items.map((m) => {
          const text = wording(m);
          return (
            <li key={m.id}>
              <strong className="pr__amount">{money(m.amount, m.currency)}</strong>
              <h3>{text.title}</h3>
              <p>{text.body}</p>
              <p><strong>{msg("intake.nextStep")}</strong> {text.next}</p>
              <p className="pr__sources small">
                {m.sources.map((s) => (
                  <a key={`${s.documentId}|${s.file}|${s.where}`} href={sourceHref(s)} className="pr__file">{s.file}, {s.where}</a>
                ))}
              </p>
            </li>
          );
        })}
      </ul>
    </section>
  );
}
