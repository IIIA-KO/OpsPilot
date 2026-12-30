import { Navigate } from "react-router";
import { useAccount } from "../../features/auth/session";

export function HomeRedirect() {
  const { workspaces, demo } = useAccount();
  const [first, second] = workspaces;
  if (demo && first) {
    return <Navigate to={`/workspaces/${first.id}/demo`} replace />;
  }

  return (
    <Navigate to={first && !second ? `/workspaces/${first.id}` : "/workspaces"} replace />
  );
}
