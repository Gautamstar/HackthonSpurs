import { useEffect } from "react";
import type { WorkspaceUser } from "./api/auth";
import { AppShell } from "./components/AppShell";
import { allNav } from "./components/nav";
import { PassportView } from "./components/PassportView";
import { useDemoData } from "./data";
import { useIntake } from "./data/intake/useIntake";
import { sampleData } from "./data/sample";
import { setActor } from "./data/settings";
import { BuyerAccess } from "./pages/BuyerAccess";
import { Documents } from "./pages/Documents";
import { DocumentsSearch } from "./pages/DocumentsSearch";
import { Passports } from "./pages/Passports";
import { Problems } from "./pages/Problems";
import { ProductEvidence } from "./pages/ProductEvidence";
import { ReviewQueue } from "./pages/ReviewQueue";
import { Settings } from "./pages/Settings";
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

/** Render the authorized route and expose demo mutations only to the supplied administrator. */
export function Workspace({ route, user, accountChanged, onSignOut, signingOut, signOutProblem }: WorkspaceProps) {
  const demo = useDemoData();
  const { id } = route;
  const label = allNav.find((n) => n.id === id)?.label ?? "";
  const intake = useIntake(demo);
  const canManage = user.role === "admin";

  useEffect(() => setActor(user.displayName), [user.displayName]);
  useEffect(() => { document.title = `${label} · Origin Vault`; }, [label]);

  return (
    <AppShell active={id} badges={{ review: intake.pending }} user={user} onSignOut={onSignOut} signingOut={signingOut}>
      {signOutProblem && <p className="notice" role="alert">{signOutProblem}</p>}
      {id === "problems" || id === "products" || id === "review" ? (
        <p className="notice">
          Demo records: {demo.label}. {intake.approved
            ? `${intake.approved} approved ${intake.approved === 1 ? "value" : "values"} from your uploads included.`
            : id === "problems" ? "Unreviewed values from your uploads are listed and marked."
              : "Values from your uploads are added once approved."}
        </p>
      ) : null}
      {id === "problems" ? (
        <Problems product={intake.product} certificates={intake.certificates} unread={intake.unread.length}
          canUpload={canManage} />
      ) : id === "documents" ? (
        <Documents documentId={route.documentId} page={route.documentPage} canUpload={canManage} />
      ) : id === "search" ? (
        <DocumentsSearch key={route.documentId} documentId={route.documentId} />
      ) : id === "products" ? (
        <ProductEvidence product={intake.product} manufacturer={demo.passport.manufacturer} canEdit={canManage} />
      ) : id === "review" ? (
        <ReviewQueue key={route.documentId} items={intake.review} issues={intake.issues} unread={intake.unread}
          openId={route.documentId} canReview={canManage} />
      ) : id === "passports" ? (
        <>
          <p className="notice">Passport preview. Values approved from uploads stay in this browser and are not in the buyer link.</p>
          {canManage
            ? <Passports passport={intake.passport} linkFields={demo.passport === sampleData.passport ? sampleData.passport.fields.length : 0} />
            : <PassportView passport={intake.passport} />}
        </>
      ) : id === "access" ? (
        canManage ? <BuyerAccess passport={sampleData.passport} />
          : <p role="alert">Only administrators can manage buyer access.</p>
      ) : id === "settings" ? (
        <Settings passport={sampleData.passport} canManage={canManage} />
      ) : id === "users" ? (
        canManage ? <Users currentUser={user} onAccountChanged={accountChanged} />
          : <p role="alert">Only administrators can manage users.</p>
      ) : (
        <>
          <h1 style={{ margin: "0 0 8px", fontSize: 26 }}>{label}</h1>
          <p style={{ margin: 0, color: "var(--muted)" }}>This screen is not built yet.</p>
        </>
      )}
    </AppShell>
  );
}
