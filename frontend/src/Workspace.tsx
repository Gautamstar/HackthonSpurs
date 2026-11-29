import { t as msg } from "./i18n/messages";
import { useEffect, useState } from "react";
import type { WorkspaceUser } from "./api/auth";
import { apiMode } from "./api/client";
import { isDirectoryCollection } from "./api/evidenceDirectory";
import { AppShell } from "./components/AppShell";
import { allNav } from "./components/nav";
import { PassportView } from "./components/PassportView";
import { useDemoData } from "./data";
import { useConfirmedHsCodes } from "./data/hsStore";
import { clearReadings } from "./data/intake/readings";
import { shortName, useIntake } from "./data/intake/useIntake";
import { sampleData } from "./data/sample";
import { setActor } from "./data/settings";
import { useReceiptLinks } from "./data/useReceiptLinks";
import { catalogHref, createDirectoryNavigation, directoryHref } from "./data/directoryNavigation";
import { isReceiptId } from "./data/receiptRoutes";
import { BuyerAccess } from "./pages/BuyerAccess";
import { DocumentsSearch } from "./pages/DocumentsSearch";
import { Documents } from "./pages/Documents";
import { EvidenceDirectory } from "./pages/directory/EvidenceDirectory";
import { Passports } from "./pages/Passports";
import { Problems } from "./pages/Problems";
import { ProductEvidence } from "./pages/ProductEvidence";
import { PrivateProductLines } from "./pages/PrivateProductLines";
import { ProductLineDetail } from "./pages/ProductLineDetail";
import { ProductValueTracker } from "./pages/ProductValueTracker";
import { ReviewQueue } from "./pages/ReviewQueue";
import { ReceiptEvidencePanel } from "./pages/ReceiptEvidencePanel";
import { Money } from "./pages/Money";
import { RealPassports } from "./pages/RealPassports";
import { RealProblems } from "./pages/RealProblems";
import { ReceiptReviewQueue } from "./pages/ReceiptReviewQueue";
import { Settings } from "./pages/Settings";
import { trackerHref, type TrackerSelection } from "./data/trackerAddress";
import { WorkspaceOverview } from "./pages/WorkspaceOverview";
import { Users } from "./pages/Users";
import type { WorkspaceRoute } from "./WorkspaceGate";

interface WorkspaceProps {
  route: WorkspaceRoute;
  user: WorkspaceUser;
  accountChanged: (user: WorkspaceUser, ownPasswordReset: boolean) => void;
  onSignOut: () => Promise<void>;
  signingOut: boolean;
  signOutProblem: string;
}

/** Render the authorized route, keeping persisted receipt data apart from synthetic fixture screens. */
export function Workspace({ route, user, accountChanged, onSignOut, signingOut, signOutProblem }: WorkspaceProps) {
  const [lastScope, setLastScope] = useState<TrackerSelection>();
  const [directory] = useState(createDirectoryNavigation);
  const demo = useDemoData();
  const { id } = route;
  const item = allNav.find((n) => n.id === id);
  const label = item ? msg(item.label) : "";
  const real = apiMode === "http";
  const fixtureQueue = real && id === "review" && route.documentId === "demo";
  const intake = useIntake(demo, !real);
  const links = useReceiptLinks(user.id, real);
  const hs = useConfirmedHsCodes();
  const canManage = user.role === "admin";
  const evaluation = user.role === "judge";
  const canEvaluate = canManage || evaluation;
  const scope = route.directoryScope;

  // The sample company is invented, so claims in real receipts are never checked against its name.
  const scanName = demo.passport === sampleData.passport ? "" : shortName(demo.passport.manufacturer);

  // Only the built-in sample passport can be shared through a buyer link.
  const sampleLinkFields = demo.passport === sampleData.passport ? sampleData.passport.fields.length : 0;

  useEffect(() => setActor(user.displayName), [user.displayName]);
  useEffect(() => () => clearReadings(), [user.id]);
  useEffect(() => { document.title = msg("workspace.originVault", label); }, [label]);

  const fixtureNotice = <p className="notice">{msg("receiptReview.fixtureOnly", demo.label)}</p>;

  return (
    <AppShell active={id} badges={real ? {} : { review: intake.pending }} user={user} onSignOut={onSignOut} signingOut={signingOut}>
      {signOutProblem && <p className="notice" role="alert">{signOutProblem}</p>}
      {evaluation && <p className="notice">{msg("signIn.judgeWorkspaceNotice")}</p>}
      {!real && (id === "problems" || id === "products" || id === "review") ? (
        <p className="notice">
          {msg("intake.demoRecords", demo.label)} {intake.approved
            ? msg(intake.approved === 1 ? "intake.oneApprovedIncluded" : "intake.approvedIncluded", intake.approved)
            : msg(id === "problems" ? "intake.unreviewedListed" : "intake.addedOnceApproved")}
        </p>
      ) : null}
      {id === "workspace" ? <WorkspaceOverview real={real} lastScope={lastScope} manufacturer={scanName} canScan={canManage}
        canUpload={canEvaluate} /> : id === "problems" ? (
        real ? <RealProblems address={route.documentId} receipts={links.ids} manufacturer={scanName} canScan={canManage}
          onForget={links.forget}
          sample={<>{fixtureNotice}<Problems product={intake.product} certificates={intake.certificates}
            unread={intake.unread.length} canUpload={canManage} nested /></>} />
          : <Problems product={intake.product} certificates={intake.certificates} unread={intake.unread.length}
            canUpload={canManage} />
      ) : id === "money" ? (
        canManage ? <Money real={real} receipts={links.ids} manufacturer={scanName} uploads={intake.money} />
          : <p role="alert">{msg("money.adminOnly")}</p>
      ) : id === "documents" ? (
        <Documents documentId={route.documentId} address={route.documentAddress} addressKey={route.addressKey}
          scope={scope} navigation={directory} canUpload={canEvaluate} localOnly={evaluation} rememberReceipt={links.remember}
          savedChecks={canManage && real ? links : undefined} />
      ) : real && isDirectoryCollection(id) && (!route.documentId || id === "products" && route.documentId === "revisions") ? (
        scope === false ? <section className="directory"><h1>{msg(`directory.${id}`)}</h1>
          <p role="alert">{msg("directory.invalidScope")}</p><a href={directoryHref(id)}>{msg("directory.clearScope")}</a>
        </section> : <>
          <EvidenceDirectory key={id === "products" ? catalogHref(!!route.documentId, scope) : directoryHref(id, scope)}
            collection={id} scope={scope} navigation={directory}
            catalog={id === "products" ? route.documentId ? "revisions" : "articles" : undefined} />
          {id === "products" && <nav className="directory__product-tools" aria-label={msg("directory.productTools")}>
            <a href={directoryHref("materials", scope || undefined)}>{msg("directory.materials")}</a>
            <a href={directoryHref("results", scope || undefined)}>{msg("directory.results")}</a>
            <a href="#/products/lines">{msg("privateProduct.title")}</a>
            <a href={trackerHref(lastScope)}>{lastScope ? msg("hybrid.resume", lastScope.productKey, lastScope.revision) : msg("tracker.open")}</a>
            <a href="#/products/demo">{msg("tracker.openDemoProduct")}</a>
          </nav>}
        </>
      ) : id === "search" ? (
        evaluation ? <p role="status">{msg("signIn.judgeToolsUnavailable")}</p>
          : <DocumentsSearch key={route.documentId} documentId={route.documentId} />
      ) : id === "products" ? (
        !real || route.documentId === "demo" ? <>
          {real && <>{fixtureNotice}<p><a href="#/products">{msg("privateProduct.title")}</a></p></>}
          <ProductEvidence product={intake.product} hs={intake.hs} origin={intake.origin} manufacturer={demo.passport.manufacturer}
            canEdit={canManage && !real} canDecide={canManage && !real} />
        </> : route.tracker ? (
          <ProductValueTracker address={route.tracker} onScope={setLastScope} />
        ) : route.productLineId !== undefined ? (
          isReceiptId(route.productLineId)
            ? <ProductLineDetail key={route.productLineId} id={route.productLineId} canManage={canEvaluate} />
            : <p role="alert">{msg("privateProduct.invalidLine")}</p>
        ) : route.documentId === "lines" ? (
          <PrivateProductLines canManage={canEvaluate} directoryOnly />
        ) : route.documentId ? (
          <ReceiptEvidencePanel receipt={route.documentId} screen="products" />
        ) : <PrivateProductLines canManage={canEvaluate} lastScope={lastScope} />
      ) : id === "review" ? (
        real && !fixtureQueue
          ? <ReceiptReviewQueue receipt={route.documentId} assertion={route.assertionId} canReview={canEvaluate}
            bookmarks={links.ids} rememberReceipt={links.remember} />
          : <>
            {fixtureQueue && <>{fixtureNotice}<p><a href="#/review">{msg("receiptReview.backToReal")}</a></p></>}
            <ReviewQueue key={route.documentId} items={intake.review} issues={intake.issues} unread={intake.unread}
              openId={route.documentId} canReview={canManage} />
          </>
      ) : id === "passports" ? (
        real && canManage ? <RealPassports address={route.documentId}
          sample={<>{fixtureNotice}<Passports passport={intake.passport} linkFields={sampleLinkFields} hs={hs} /></>} />
          : real && route.documentId && route.documentId !== "sample" ?
            <p role="alert">{msg("demoPassport.admin")} <a href="#/documents">{msg("documents.documents")}</a></p> : <>
              {real ? fixtureNotice : <p className="notice">{msg("intake.passportNotice")}</p>}
              {canManage ? <Passports passport={intake.passport} linkFields={sampleLinkFields} hs={hs} />
                : <PassportView passport={intake.passport} />}
            </>
      ) : id === "access" ? (
        canManage ? <>{real && <p className="notice">{msg("hybrid.buyerDemo")}</p>}<BuyerAccess passport={sampleData.passport} /></>
          : <p role="alert">{msg("workspace.onlyAdministratorsCanManageBuyerAccess")}</p>
      ) : id === "settings" ? (
        <Settings passport={sampleData.passport} canManage={canManage} />
      ) : id === "users" ? (
        canManage ? <Users currentUser={user} onAccountChanged={accountChanged} />
          : <p role="alert">{msg("workspace.onlyAdministratorsCanManageUsers")}</p>
      ) : (
        <>
          <h1 style={{ margin: "0 0 8px", fontSize: 26 }}>{label}</h1>
          <p style={{ margin: 0, color: "var(--muted)" }}>{msg("workspace.thisScreenIsNotBuiltYet")}</p>
        </>
      )}
    </AppShell>
  );
}
