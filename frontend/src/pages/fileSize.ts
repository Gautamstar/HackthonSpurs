import { t } from "../i18n/messages";
import { decimal } from "../i18n/number";

/** Show file size in the current UI language using the inspector's shared units. */
export function formatSize(bytes: number): string {
  if (bytes < 1024) return t("documentInspector.b", bytes);
  if (bytes < 1024 * 1024) return t("documentInspector.kB", decimal(bytes / 1024, 1));
  return t("documentInspector.mB", decimal(bytes / (1024 * 1024), 1));
}
