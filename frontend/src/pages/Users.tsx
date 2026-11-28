import { useNotice } from "../i18n/useNotice";
import { t as msg } from "../i18n/messages";
import { useEffect, useState } from "react";
import { listUsers, roleLabel, type WorkspaceUser } from "../api/auth";
import { describeProblem } from "../api/client";
import { ApiError } from "../api/errors";
import { UserEditor } from "./UserEditor";
import "./WorkspaceAccess.css";

interface UsersProps {
  currentUser: WorkspaceUser;
  onAccountChanged: (account: WorkspaceUser, ownPasswordReset: boolean) => void;
}

/** List and maintain workspace accounts while exposing changes that affect the supplied current user. */
export function Users({ currentUser, onAccountChanged }: UsersProps) {
  const [users, setUsers] = useState<WorkspaceUser[]>();
  const [editing, setEditing] = useState<string>();
  const [loadError, setLoadError] = useNotice();
  const [notice, setNotice] = useNotice();
  const [version, setVersion] = useState(0);
  const target = users?.find((user) => user.id === editing);

  useEffect(() => {
    const controller = new AbortController();
    void listUsers(controller.signal).then((value) => {
      if (!controller.signal.aborted) setUsers(value);
    }).catch((reason) => {
      if (!controller.signal.aborted) setLoadError(() => reason instanceof ApiError
        ? describeProblem(reason.problem.code) : msg("users.couldNotLoadTheUserList"));
    });
    return () => controller.abort();
  }, [version, setLoadError]);

  /** Update the list with the returned account and notify the gate of a self change. */
  function saved(account: WorkspaceUser, passwordChanged: boolean) {
    setUsers((previous) => [...(previous ?? []).filter((user) => user.id !== account.id), account]
      .sort((a, b) => a.username.localeCompare(b.username, undefined, { sensitivity: "base" })));
    setNotice(() => target ? msg("users.userUpdated") : msg("users.userCreated"));
    setEditing(undefined);
    if (account.id === currentUser.id) onAccountChanged(account, passwordChanged);
  }

  return (
    <div className="users">
      <header>
        <h1>{msg("users.users")}</h1>
        <p className="muted">{msg("users.administratorsManageAccessAndUploadsReadersCan")}</p>
      </header>
      {notice && <p role="status">{notice}</p>}
      {!users && !loadError && <p role="status">{msg("users.loadingUsers")}</p>}
      {loadError && <div>
        <p role="alert">{loadError}</p>
        <button type="button" className="btn" onClick={() => { setLoadError(null); setVersion((v) => v + 1); }}>{msg("users.retryList")}</button>
      </div>}
      {users && <section className="panel users__list" aria-labelledby="users-list-title">
        <h2 id="users-list-title">{msg("users.workspaceUsers")}</h2>
        <table aria-labelledby="users-list-title">
          <thead><tr>
            <th scope="col">{msg("signIn.username")}</th><th scope="col">{msg("userEditor.displayName")}</th><th scope="col">{msg("userEditor.role")}</th>
            <th scope="col">{msg("buyerAccess.status")}</th><th scope="col"><span className="visually-hidden">{msg("buyerAccess.actions")}</span></th>
          </tr></thead>
          <tbody>{users.map((user) => <tr key={user.id}>
            <td>{user.username}{user.id === currentUser.id && <span className="muted small"> {msg("users.you")}</span>}</td>
            <td>{user.displayName}</td><td>{msg(roleLabel[user.role])}</td><td>{user.active ? msg("buyerAccess.active") : msg("users.inactive")}</td>
            <td>
              <button type="button" className="btn btn--sm" aria-label={msg("users.edit", user.username)}
                onClick={() => { setNotice(null); setEditing(user.id); }}>{msg("reviewField.edit")}</button>
            </td>
          </tr>)}</tbody>
        </table>
      </section>}
      {users && <UserEditor key={target?.id ?? "create"} account={target} self={target?.id === currentUser.id}
        onSaved={saved} onCancel={target ? () => { setEditing(undefined); } : undefined} />}
    </div>
  );
}
