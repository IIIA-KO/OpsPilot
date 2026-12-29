import { Link } from "react-router";
import { usePageTitle } from "../../shared/usePageTitle";

export function NotFoundPage() {
  usePageTitle("Page not found");

  return (
    <div className="grid gap-2 p-5">
      <h1 className="text-xl font-semibold">Page not found</h1>
      <p>It does not exist, or your account has no access to it.</p>
      <p>
        <Link to="/">Go to the start page</Link>
      </p>
    </div>
  );
}
