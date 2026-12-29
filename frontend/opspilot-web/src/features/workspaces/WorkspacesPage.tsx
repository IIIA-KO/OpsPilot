import { Link } from "react-router";
import { usePageTitle } from "../../shared/usePageTitle";
import { useAccount } from "../auth/session";

export function WorkspacesPage() {
  usePageTitle("Workspaces");
  const { workspaces } = useAccount();

  return (
    <div className="grid max-w-xl gap-4 p-5">
      <h1 className="text-xl font-semibold">Workspaces</h1>
      {workspaces.length === 0 ? (
        <p>
          Your account has no workspace yet. Ask an owner or admin of one to invite you,
          with the email address of this account.
        </p>
      ) : (
        <ul className="border border-line bg-panel">
          {workspaces.map((workspace) => (
            <li key={workspace.id} className="border-b border-line last:border-b-0">
              <Link
                to={`/workspaces/${workspace.id}`}
                className="flex justify-between gap-4 px-3.5 py-2.5 text-ink no-underline hover:bg-soft"
              >
                <span className="font-medium">{workspace.name}</span>
                <span className="text-mute">{workspace.role}</span>
              </Link>
            </li>
          ))}
        </ul>
      )}
    </div>
  );
}
