import { useNotice } from "./i18n/useNotice";
import { t as msg } from "./i18n/messages";
import { useState } from "react";
import { logout, type WorkspaceUser } from "./api/auth";
import type { RouteId } from "./components/nav";
import type { DirectoryScope } from "./api/evidenceDirectory";
import type { DocumentAddress } from "./data/receiptRoutes";
import type { TrackerAddress } from "./data/trackerAddress";
import { Landing } from "./pages/Landing";
import { SignIn } from "./pages/SignIn";
import { useWorkspaceSession } from "./useWorkspaceSession";
import { useJudgeEntry } from "./useJudgeEntry";
import { Workspace } from "./Workspace";

export interface WorkspaceRoute {
  kind: "app";
  id: RouteId;
  documentId: string;
  documentAddress?: DocumentAddress;
  directoryScope?: DirectoryScope | false;
  addressKey?: string;
  assertionId?: string;
  productLineId?: string;
  tracker?: TrackerAddress;
}

/** Mount the supplied private route only after the server verifies the current account. */
export function WorkspaceGate({ route }: { route: WorkspaceRoute }) {
  const { session, check, accept, lock } = useWorkspaceSession();
  const judge = useJudgeEntry(session.kind === "guest", accept);
  const [leaving, setLeaving] = useState(false);
  const [problem, setProblem] = useNotice();
  const [authView, setAuthView] = useState<"default" | "intro" | "return">("default");
  const isRoot = route.addressKey === "";
  const canOpenIntro = session.kind === "guest" && !session.expired && /^$|^workspace\/?$/.test(route.addressKey ?? "");

  /** Revoke the cookie first, then unmount workspace data, or report a sign-out failure. */
  async function signOut() {
    if (leaving) return;
    setLeaving(true);
    setProblem(null);
    try {
      await logout();
      setAuthView("return");
      lock();
    } catch {
      setProblem(() => msg("workspaceGate.signOutCouldNotBeConfirmedTry"));
    } finally {
      setLeaving(false);
    }
  }

  const showIntro = authView === "intro" || (isRoot && authView === "default");
  const judgeButton = judge.open ? <button className="btn" type="button" disabled={judge.busy}
    onClick={() => void judge.enter()}>{msg(judge.busy ? "signIn.signingIn" : "signIn.judgeLogin")}</button> : undefined;
  const judgeProblem = judge.failed ? <p role="alert">{msg("signIn.judgeUnavailable")}</p> : undefined;
  if (canOpenIntro && showIntro) return <Landing onStart={() => setAuthView("return")}
    judgeButton={judgeButton} judgeProblem={judgeProblem} judgeBusy={judge.busy} />;
  if (session.kind !== "ready") return (
    <SignIn onIntro={canOpenIntro ? () => setAuthView("intro") : undefined}
      judgeButton={judgeButton} judgeProblem={judgeProblem} judgeBusy={judge.busy}
      returnFocus={canOpenIntro && authView === "return"} state={session.kind}
      expired={session.kind === "guest" && session.expired} onRetry={check} onSignIn={(user) => {
        setProblem(null);
        accept(user);
      }} />
  );

  const { user } = session;
  /** Refresh the current identity when the current user edits their account, or lock it after a password change. */
  const accountChanged = (updated: WorkspaceUser, ownPasswordReset: boolean) => {
    if (updated.id !== user.id) return;
    if (ownPasswordReset) lock(true);
    else accept(updated);
  };

  return <Workspace key={`${user.id}:${user.role}`} route={route} user={user} accountChanged={accountChanged}
    onSignOut={signOut} signingOut={leaving} signOutProblem={problem} />;
}
