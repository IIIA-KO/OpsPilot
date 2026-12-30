import { LoaderCircle } from "lucide-react";
import type { ComponentProps } from "react";
import { Link } from "react-router";

type Look = "primary" | "plain" | "quiet" | "danger";

const base =
  "relative inline-flex min-h-9 pointer-coarse:min-h-11 items-center justify-center gap-2 rounded-ui border px-3.5 py-1.5 font-medium no-underline transition-colors duration-150 disabled:cursor-not-allowed disabled:opacity-60";

const looks: Record<Look, string> = {
  primary: "border-accent bg-accent text-on-accent hover:opacity-90",
  plain: "border-line bg-panel text-ink hover:bg-soft",
  quiet: "border-transparent text-mute hover:bg-soft hover:text-ink",
  danger: "border-bad bg-panel text-bad hover:bg-bad-soft",
};

interface ButtonProps extends Omit<ComponentProps<"button">, "className"> {
  look?: Look;
  busy?: boolean;
}

export function Button({
  look = "plain",
  busy = false,
  type = "button",
  disabled,
  children,
  ...rest
}: ButtonProps) {
  return (
    <button
      type={type}
      disabled={disabled === true || busy}
      aria-busy={busy}
      className={`${base} ${looks[look]}`}
      {...rest}
    >
      <span
        className={`inline-flex items-center gap-2 transition-opacity ${busy ? "opacity-0 delay-200" : ""}`}
      >
        {children}
      </span>
      {busy && (
        <span
          aria-hidden="true"
          className="absolute transition-opacity delay-200 starting:opacity-0"
        >
          <LoaderCircle size={18} className="motion-safe:animate-spin" />
        </span>
      )}
    </button>
  );
}

interface ButtonLinkProps {
  to: string;
  look?: Look;
  "aria-label"?: string;
  children: React.ReactNode;
}

export function ButtonLink({
  to,
  look = "plain",
  "aria-label": label,
  children,
}: ButtonLinkProps) {
  return (
    <Link to={to} aria-label={label} className={`${base} ${looks[look]}`}>
      {children}
    </Link>
  );
}
