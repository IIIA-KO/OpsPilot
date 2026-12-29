import { Link } from "react-router";

export function BackLink({ to, children }: { to: string; children: string }) {
  return (
    <p className="md:hidden">
      <Link to={to}>{children}</Link>
    </p>
  );
}
