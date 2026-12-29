import { Navigate, Outlet, useLocation } from "react-router";
import { AccountContext, useSession } from "../features/auth/session";
import { QueryView } from "../shared/components/QueryView";

export function RequireSession() {
  const session = useSession();
  const { pathname, search } = useLocation();

  return (
    <QueryView query={session} loading="Loading OpsPilot…">
      {({ account, expired }) =>
        account ? (
          <AccountContext value={account}>
            <Outlet />
          </AccountContext>
        ) : (
          <Navigate
            to="/login"
            replace
            state={expired || pathname !== "/" ? { from: pathname + search } : null}
          />
        )
      }
    </QueryView>
  );
}
