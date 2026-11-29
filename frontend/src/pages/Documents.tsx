import { backToBusinessHref, followFicheLink } from "../data/ficheNavigation";
import { useEffect, useRef, useState } from "react";
import { apiMode } from "../api/client";
import { observationsUrl, type ObservationPage } from "../api/observations";
import type { DirectoryScope } from "../api/evidenceDirectory";
import { directoryHref, type DirectoryNavigation } from "../data/directoryNavigation";
import { ficheHref, isReceiptId, readingHref, receiptHref, type DocumentAddress } from "../data/receiptRoutes";
import { matchesTrackerObservation, trackerOrigin, trackerReturnHref, withTrackerOrigin } from "../data/trackerNavigation";
import { t } from "../i18n/messages";
import { EvidenceDirectory } from "./directory/EvidenceDirectory";
import { DocumentFiche } from "./DocumentFiche";
import { DocumentReading } from "./DocumentReading";
import { DocumentUploadPanel } from "./DocumentUploadPanel";
import type { LocalSavedChecks } from "../data/useReceiptLinks";
import { DocumentUtilities } from "./DocumentUtilities";
import { requestedWorkIssue } from "./work/workTargets";
import { ResumeWork } from "./work/ResumeWork";
import { ReadProblem } from "./fiche/ReadProblem";
import { usePrivateRead } from "./fiche/usePrivateRead";
import "../styles/ui.css";
import "./Documents.css";
import { emptyBatch, type UploadBatch } from "./uploadBatch";

interface DocumentsProps {
  documentId: string;
  address?: DocumentAddress;
  addressKey?: string;
  scope?: DirectoryScope | false;
  navigation: DirectoryNavigation;
  canUpload: boolean;
  localOnly?: boolean;
  rememberReceipt: (receipt: string) => void;
  savedChecks?: LocalSavedChecks;
  /** Receipts this browser feeds into Open problems and the KPIs. */
  saved?: string[];
  forgetReceipt?: (receipt: string) => void;
}

/** Open an exact technical reading or provisional fiche with safe, account-local return navigation. */
function DocumentDetail({ documentId, address, addressKey, navigation, canUpload, localOnly, rememberReceipt }: DocumentsProps) {
  const back = useRef<HTMLAnchorElement>(null);
  const real = apiMode === "http";
  const origin = navigation.origin(documentId);
  const returnList = origin?.href ?? directoryHref("documents");
  const isReading = address?.kind === "reading";
  const workIssue = requestedWorkIssue(new URLSearchParams(window.location.hash.split("?")[1]));
  const fromTracker = trackerOrigin(documentId, address, window.location.hash.split("?")[1]);
  const pin = real && isReading && fromTracker ? fromTracker.focus.pin : undefined;
  const citationPin = usePrivateRead<ObservationPage>(pin ?
    observationsUrl(pin.documentId, pin.projectionVersion, pin.rowKey, undefined, pin.sourceFingerprint) : null);
  const locator = isReading ? address.locator : undefined;
  useEffect(() => {
    if (!locator) back.current?.focus();
  }, [addressKey, locator]);

  if (!isReceiptId(documentId) || address?.kind === "invalid" || fromTracker === false)
    return <section className="docs">
      <h1>{t("directory.documents")}</h1>
      <p role="alert">{t("documents.invalidDocumentLink")}</p>
      <a href={returnList}>{t("directory.return", t(`directory.${origin?.collection ?? "documents"}`))}</a>
    </section>;

  if (!real || isReading)
    return <section className="docs">
      <nav onClick={followFicheLink} className="directory__back" aria-label={t("directory.navigation")}>
        <a ref={back} data-fiche-return href={real ?
          withTrackerOrigin(backToBusinessHref(documentId, address?.rowKey, address?.projectionVersion, workIssue), fromTracker) : returnList}>
          {real ? t("directory.backToReading") : t("directory.return", t("directory.documents"))}
        </a>
        {real && origin && <a href={returnList}>{t("directory.return", t(`directory.${origin.collection}`))}</a>}
        {fromTracker && <a href={trackerReturnHref(fromTracker)}>{t("tracker.backToTracker")}</a>}
        {!fromTracker && <a href={receiptHref("review", documentId)}>{t(real ? "receiptReview.openReview" : "intake.reviewYourUploads")}</a>}
      </nav>
      <h1>{t(real ? "directory.technicalTitle" : "docs.title")}</h1>
      {!pin || matchesTrackerObservation(citationPin.data, pin) ?
        <DocumentReading key={addressKey ?? documentId} id={documentId} locator={locator} quote={address?.kind === "reading" ? address.quote : undefined}
          canReindex={canUpload && !localOnly} onVerified={real ? rememberReceipt : undefined} /> :
        citationPin.error ? <ReadProblem code={citationPin.error} retry={citationPin.retry} /> :
          citationPin.data ? <p role="alert">{t("tracker.materialUnavailableHelp")}</p> : <p role="status">{t("fiche.loading")}</p>}
    </section>;

  return <section className="docs">
    <nav onClick={followFicheLink} className="directory__back" aria-label={t("directory.navigation")}>
      {fromTracker ? <a ref={back} href={trackerReturnHref(fromTracker)}>{t("tracker.backToTracker")}</a>
        : <a ref={back} href={returnList}>{t("directory.return", t(`directory.${origin?.collection ?? "documents"}`))}</a>}
    </nav>
    <DocumentFiche key={addressKey ?? documentId} documentId={documentId}
      rowKey={address?.rowKey} projectionVersion={address?.projectionVersion} canManage={canUpload} tracker={fromTracker} navigation={navigation} />
  </section>;
}

/** Present business discovery first; one explicit admin upload preserves each format’s announced processing route. */
export function Documents(props: DocumentsProps) {
  const { documentId, scope, navigation, canUpload, rememberReceipt } = props;
  const add = useRef<HTMLDivElement>(null);
  useEffect(() => { if (props.addressKey === "documents?upload=1" && canUpload) add.current?.focus(); }, [props.addressKey, canUpload]);
  const [batch, setBatch] = useState<UploadBatch>(emptyBatch);
  const real = apiMode === "http";

  /** Route a newly accepted real receipt to its own fiche without asking for another file. */
  function openReceipt(id: string) {
    if (real) rememberReceipt(id);
    window.location.hash = real ? ficheHref(id) : readingHref(id);
  }

  if (documentId) return <DocumentDetail {...props} />;
  if (real && scope === false)
    return <section className="docs"><h1>{t("directory.documents")}</h1>
      <p role="alert">{t("directory.invalidScope")}</p><a href={directoryHref("documents")}>{t("directory.clearScope")}</a>
    </section>;

  return <section className="docs">
    {real ? <div id="hybrid-inventory">
      <EvidenceDirectory key={directoryHref("documents", scope || undefined)}
        collection="documents" scope={scope || undefined} navigation={navigation}
        beforeFilters={canUpload && !scope && !props.localOnly && <ResumeWork />} savedChecks={props.savedChecks}
        action={canUpload && <button className="btn directory__add" type="button" onClick={() => add.current?.focus()}>
          {t("hybrid.addDocument")}
        </button>} />
    </div> : <header className="docs__hero"><div>
      <h1>{t("docs.title")}</h1>
      <p className="docs__subtitle">{t("documents.mockModeResultsAreInventedKeptIn")}</p>
    </div></header>}
    {canUpload && <div ref={add} className="directory__upload" tabIndex={-1}>
      <DocumentUploadPanel batch={batch} setBatch={setBatch} localOnly={props.localOnly}
        onSelect={() => undefined} onAccepted={openReceipt} />
    </div>}
    {real && !props.localOnly && <DocumentUtilities canManage={canUpload} />}
  </section>;
}
