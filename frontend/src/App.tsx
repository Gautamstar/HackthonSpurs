import { isLanguage, useLanguage, type Language } from "./i18n/locale";
import { useEffect, useState } from "react";
import { isDirectoryCollection } from "./api/evidenceDirectory";
import { allNav, type RouteId } from "./components/nav";
import { sampleData } from "./data/sample";
import { parseDirectoryScope } from "./data/directoryNavigation";
import { parseDocumentAddress } from "./data/receiptRoutes";
import { parseTrackerAddress } from "./data/trackerAddress";
import { useApplyAppearance, useSettings } from "./data/settings";
import { PublicPassport } from "./pages/PublicPassport";
import { WorkspaceGate, type WorkspaceRoute } from "./WorkspaceGate";

type Route = WorkspaceRoute
  | { kind: "public-passport"; productId: string; share: number[]; lots: boolean; language?: Language };

/** Resolve workspace, receipt, page, or demo passport from the browser hash.
 * @param hash - Current browser hash including optional query parameters.
 * @param startPage - Screen to open when the hash names none.
 */
function parseHash(hash: string, startPage: RouteId): Route {
  const raw = hash.replace(/^#\/?/, "");
  const queryStart = raw.indexOf("?");
  const path = queryStart < 0 ? raw : raw.slice(0, queryStart);
  const query = queryStart < 0 ? "" : raw.slice(queryStart + 1);
  const parts = path.replace(/\/$/, "").split("/");

  // Buyer-facing link opened from the QR code: #/p/<productId>?share=0,2&lots=1
  if (parts[0] === "p" && parts[1]) {
    const q = new URLSearchParams(query);
    const share = (q.get("share") ?? "")
      .split(",")
      .filter((s) => s !== "")
      .map(Number)
      .filter(Number.isInteger);
    try {
      const language = q.get("lang");
      return { kind: "public-passport", language: isLanguage(language) ? language : undefined, productId: decodeURIComponent(parts[1]), share, lots: q.get("lots") !== "0" };
    } catch {
      return { kind: "app", id: startPage, documentId: "" };
    }
  }

  const id = parts[0];
  return {
    kind: "app",
    id: allNav.find((n) => n.id === id)?.id ?? startPage,
    documentId: parts[1] ?? "",
    documentAddress: id === "documents" && parts[1] ? parseDocumentAddress(parts.slice(2), query) : undefined,
    directoryScope: isDirectoryCollection(id) && (!parts[1] || path === "products/revisions") ? (id === "documents" && query === "upload=1" ? undefined : parseDirectoryScope(query)) : undefined,
    addressKey: raw,
    assertionId: id === "review" && parts[2] === "assertion" ? parts[3] ?? "" : undefined,
    productLineId: id === "products" && parts[1] === "line" ? parts[2] ?? "" : undefined,
    tracker: id === "products" && path === "products/tracker" ? parseTrackerAddress(query) : undefined,
  };
}

/** Track hash navigation without issuing HTTP requests. */
function useRoute(startPage: RouteId) {
  const [hash, setHash] = useState(() => window.location.hash);
  useEffect(() => {
    /** Update the current route from the browser hash. */
    const onHash = () => setHash(window.location.hash);
    window.addEventListener("hashchange", onHash);
    return () => window.removeEventListener("hashchange", onHash);
  }, []);
  return parseHash(hash, startPage);
}

/** Render the active workspace or isolated public demo passport. */
export default function App() {
  useLanguage();
  const { startPage } = useSettings();
  const route = useRoute(startPage);
  useApplyAppearance();

  if (route.kind === "public-passport") {
    return <PublicPassport language={route.language} passport={sampleData.passport} productId={route.productId} share={route.share} lots={route.lots} />;
  }
  return <WorkspaceGate route={route} />;
}
