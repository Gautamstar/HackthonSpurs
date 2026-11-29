import { useNotice } from "../i18n/useNotice";
import { t as msg } from "../i18n/messages";
import { useEffect, useRef, useState, type FormEvent, type ReactNode } from "react";
import { accountLimits, login, type WorkspaceUser } from "../api/auth";
import { describeProblem } from "../api/client";
import { ApiError } from "../api/errors";
import { LockIcon, LogoIcon } from "../components/icons";
import { ThemeToggle } from "../components/ThemeToggle";
import "./WorkspaceAccess.css";

/** The shared administrator that demo mode creates on the server. */
const DEMO_ADMIN = "demo.admin";

interface SignInProps {
  state: "checking" | "unavailable" | "guest";
  expired?: boolean;
  judgeButton?: ReactNode;
  judgeProblem?: ReactNode;
  judgeBusy?: boolean;
  onSignIn: (user: WorkspaceUser) => void;
  onRetry: () => Promise<void>;
  /** Open the optional public introduction from the fresh workspace entry. */
  onIntro?: () => void;
  /** Focus the sign-in heading when arriving from the introduction. */
  returnFocus?: boolean;
}

/** Present the session check or sign-in form and return only a verified account to the workspace gate. */
export function SignIn({ state, expired, onSignIn, onRetry, onIntro, returnFocus,
  judgeButton, judgeProblem, judgeBusy }: SignInProps) {
  const [busy, setBusy] = useState(false);
  const [problem, setProblem] = useNotice();
  const heading = useRef<HTMLHeadingElement>(null);
  const title = msg("signIn.signInOriginVault");
  useEffect(() => { document.title = title; }, [title]);
  useEffect(() => { if (returnFocus) heading.current?.focus(); }, [returnFocus]);

  // Set only when a deployment is built as a public demo. The value is then visible to every visitor.
  const demoPassword = import.meta.env.VITE_DEMO_ADMIN_PASSWORD;

  /** Ask the server for a session, reporting a refusal or an unreachable workspace. */
  async function signIn(username: string, password: string) {
    setProblem(null);
    setBusy(true);
    try {
      onSignIn(await login(username, password));
    } catch (error) {
      setProblem(() => error instanceof ApiError ? describeProblem(error.problem.code) : msg("signIn.theWorkspaceAPICouldNotBeReached"));
    } finally {
      setBusy(false);
    }
  }

  /** Send the submitted credentials, then discard the password whether or not sign-in succeeds. */
  async function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    if (busy || judgeBusy) return;
    const form = new FormData(event.currentTarget);
    const password = event.currentTarget.elements.namedItem("password");
    await signIn(String(form.get("username")), String(form.get("password")));
    if (password instanceof HTMLInputElement) password.value = "";
  }

  return (
    <main className="signin">
      <div className="signin__theme"><ThemeToggle /></div>
      <section className="panel signin__panel" aria-labelledby="signin-title">
        <p className="signin__brand"><LogoIcon size={23} /> Origin Vault</p>
        <h1 id="signin-title" ref={heading} tabIndex={-1}>{msg("signIn.signIn")}</h1>
        <p className="muted">{msg("signIn.useYourWorkspaceAccountToAccessDocuments")}</p>
        {state === "checking" ? <p role="status">{msg("signIn.checkingYourSession")}</p> : null}
        {state === "unavailable" ? (
          <>
            <p role="alert">{msg("signIn.theWorkspaceAPIIsUnavailableYourWorkspace")}</p>
            <button type="button" className="btn" onClick={() => void onRetry()}>{msg("signIn.checkAgain")}</button>
          </>
        ) : null}
        {state === "guest" ? (
          <form className="account-form" aria-label={msg("signIn.signIn")} onSubmit={submit}>
            {expired && <p className="notice" role="status">{msg("signIn.yourSessionEndedSignInAgainTo")}</p>}
            <label>{msg("signIn.username")}
              <input name="username" autoComplete="username" maxLength={accountLimits.username} required />
            </label>
            <label>{msg("signIn.password")}
              <input name="password" type="password" autoComplete="current-password" maxLength={accountLimits.password} required />
            </label>
            <div className="account-form__actions signin__actions">
              <button className="btn btn--primary" disabled={busy || judgeBusy} type="submit">
                <LockIcon size={14} /> {busy ? msg("signIn.signingIn") : msg("signIn.signIn")}
              </button>
              <fieldset disabled={busy} className="signin__judge" hidden={!judgeButton}>{judgeButton}</fieldset>
            </div>
            {judgeProblem}
            {demoPassword && (
              <>
                <button className="btn" disabled={busy || judgeBusy} type="button"
                  onClick={() => void signIn(DEMO_ADMIN, demoPassword)}>
                  {msg("signIn.demoAdmin")}
                </button>
                <p className="muted small">{msg("signIn.demoNote")}</p>
              </>
            )}
            {problem && <p role="alert">{problem}</p>}
          </form>
        ) : null}
        {onIntro && <button type="button" className="btn btn--ghost signin__intro" disabled={busy || judgeBusy} onClick={onIntro}>
          {msg("signIn.backToIntro")}</button>}
      </section>
    </main>
  );
}
