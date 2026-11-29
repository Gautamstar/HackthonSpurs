import type { MoneyItem } from "../data/intake/money";
import { useReceiptScan } from "../data/intake/useReceiptScan";
import { t as msg } from "../i18n/messages";
import { MoneyAtStake } from "./MoneyAtStake";
import { ScanStatus } from "./ScanStatus";
import "./Problems.css";

/** The page's heading and either the amounts found or what to do when there are none. */
function Amounts({ items }: { items: MoneyItem[] }) {
  return items.length ? <MoneyAtStake items={items} /> : <p className="muted">{msg("money.none")}</p>;
}

/** Possible recoveries found in this browser's stored receipts. */
function ReceiptMoney({ receipts, manufacturer }: { receipts: string[]; manufacturer: string }) {
  const scan = useReceiptScan(receipts, manufacturer);
  return <><ScanStatus scan={scan} />{scan.total ? <Amounts items={scan.money} /> : null}</>;
}

/** Cash that could come back: from stored receipts on a real workspace, otherwise from demo uploads. */
export function Money({ real, receipts, manufacturer, uploads }: {
  real: boolean; receipts: string[]; manufacturer: string; uploads: MoneyItem[];
}) {
  return (
    <div className="pr">
      <header><h1>{msg("money.title")}</h1></header>
      {real ? <ReceiptMoney receipts={receipts} manufacturer={manufacturer} /> : <Amounts items={uploads} />}
    </div>
  );
}
