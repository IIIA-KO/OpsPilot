import { useEffect, useRef, type ReactNode } from "react";
import { NavLink, Outlet, useMatch } from "react-router";

interface ListPaneProps {
  title: string;
  path: string;
  action: ReactNode;
  children: ReactNode;
  open?: boolean;
  context?: unknown;
}

// On a phone the list and the chosen item take turns.
export function ListPane({
  title,
  path,
  action,
  children,
  open = true,
  context,
}: ListPaneProps) {
  const atList = useMatch(path) !== null;

  return (
    <div
      className={`grid min-h-full content-start md:content-stretch ${open ? "md:grid-cols-[18rem_minmax(0,1fr)]" : ""}`}
    >
      <section
        aria-label={title}
        className={`border-line bg-panel md:sticky md:top-(--page-top) md:max-h-[calc(100dvh-var(--page-top))] md:overflow-y-auto md:border-r ${atList ? "" : "hidden"} ${open ? "md:block" : "md:hidden"}`}
      >
        <div className="flex min-h-13 items-center justify-between gap-2 border-b border-line px-3.5 py-2">
          <h1 className="font-semibold">{title}</h1>
          {action}
        </div>
        {children}
      </section>
      <div className={`min-w-0 ${atList ? "hidden md:block" : ""}`}>
        <Outlet context={context} />
      </div>
    </div>
  );
}

interface ListItemProps {
  to: string | undefined;
  title: string;
  children: ReactNode;
  onIntent?: () => void;
}

export function ListItem({ to, title, children, onIntent }: ListItemProps) {
  const timer = useRef<ReturnType<typeof setTimeout>>(undefined);
  const forget = () => {
    clearTimeout(timer.current);
  };
  // A pointer that only passes over the list must not load every item.
  const intend = () => {
    forget();
    timer.current = setTimeout(() => onIntent?.(), 80);
  };
  useEffect(() => forget, []);
  const content = (
    <>
      <span className="font-medium">{title}</span>
      <span className="flex flex-wrap items-center justify-between gap-x-3 text-[13px] text-mute">
        {children}
      </span>
    </>
  );

  return (
    <li className="border-b border-line text-[14px]">
      {to === undefined ? (
        <div className="grid gap-0.5 px-3.5 py-2.5">{content}</div>
      ) : (
        <NavLink
          to={to}
          onPointerEnter={intend}
          onPointerLeave={forget}
          onFocus={intend}
          className="grid gap-0.5 px-3.5 py-2.5 text-ink no-underline transition-colors duration-150 hover:bg-soft aria-[current=page]:bg-soft"
        >
          {content}
        </NavLink>
      )}
    </li>
  );
}
