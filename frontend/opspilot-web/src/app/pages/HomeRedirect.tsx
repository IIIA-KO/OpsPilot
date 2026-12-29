import { Navigate } from "react-router";
import { useAccount } from "../../features/auth/session";

export function HomeRedirect() {
  const [first, second] = useAccount().workspaces;

  return (
    <Navigate to={first && !second ? `/workspaces/${first.id}` : "/workspaces"} replace />
  );
}
