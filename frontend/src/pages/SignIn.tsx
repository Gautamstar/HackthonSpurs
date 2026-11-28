import { useNotice } from "../i18n/useNotice";
import { t as msg } from "../i18n/messages";
import { useEffect, useState, type FormEvent } from "react";
import { accountLimits, login, type WorkspaceUser } from "../api/auth";
import { describeProblem } from "../api/client";
import { ApiError } from "../api/errors";
import { LockIcon, LogoIcon } from "../components/icons";
import { ThemeToggle } from "../components/ThemeToggle";
import "./WorkspaceAccess.css";

interface SignInProps {
  state: "checking" | "unavailable" | "guest";
  expired?: boolean;
  onSignIn: (user: WorkspaceUser) => void;
  onRetry: () => Promise<void>;
}

/** Present the session check or sign-in form and return only a verified account to the workspace gate. */
export function SignIn({ state, expired, onSignIn, onRetry }: SignInProps) {
  const [busy, setBusy] = useState(false);
  const [problem, setProblem] = useNotice();
  useEffect(() => { document.title = msg("signIn.signInOriginVault"); }, []);

  /** Send the submitted credentials, then discard the password whether or not sign-in succeeds. */
  async function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    if (busy) return;
    const form = new FormData(event.currentTarget);
    const password = event.currentTarget.elements.namedItem("password");
    setProblem(null);
    setBusy(true);
    try {
      onSignIn(await login(String(form.get("username")), String(form.get("password"))));
    } catch (error) {
      setProblem(() => error instanceof ApiError ? describeProblem(error.problem.code) : msg("signIn.theWorkspaceAPICouldNotBeReached"));
    } finally {
      if (password instanceof HTMLInputElement) password.value = "";
      setBusy(false);
    }
  }

  return (
    <main className="signin">
      <div className="signin__theme"><ThemeToggle /></div>
      <section className="panel signin__panel" aria-labelledby="signin-title">
        <p className="signin__brand"><LogoIcon size={23} /> Origin Vault</p>
        <h1 id="signin-title">{msg("signIn.signIn")}</h1>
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
            <button className="btn btn--primary" disabled={busy} type="submit">
              <LockIcon size={14} /> {busy ? msg("signIn.signingIn") : msg("signIn.signIn")}
            </button>
            {problem && <p role="alert">{problem}</p>}
          </form>
        ) : null}
      </section>
    </main>
  );
}
