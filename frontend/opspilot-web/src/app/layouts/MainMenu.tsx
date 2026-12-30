import {
  Building2,
  FlaskConical,
  History,
  House,
  LogOut,
  Moon,
  Plug,
  SearchCheck,
  Sparkles,
  Sun,
  UserRound,
  Users,
  type LucideIcon,
} from "lucide-react";
import { Link, NavLink } from "react-router";
import { config } from "../../config";
import { useAccount, type WorkspaceMembership } from "../../features/auth/session";
import { canManage } from "../../features/workspaces/workspace";
import { setTheme, useDarkTheme } from "../../shared/theme/theme";
import { WorkspaceSwitcher } from "./WorkspaceSwitcher";

const item =
  "group relative flex size-11 items-center justify-center gap-3 rounded-ui text-[14px] text-white/75 no-underline transition-colors duration-150 hover:bg-white/15 hover:text-white aria-[current=page]:bg-accent/40 aria-[current=page]:text-white focus-visible:outline-white disabled:opacity-60 named:h-9 named:w-full named:justify-start named:px-3 named:pointer-coarse:h-11";

// The name stands next to the icon where there is room, and is a tooltip where there is not.
function Name({ children }: { children: string }) {
  return (
    <span
      aria-hidden="true"
      className="pointer-events-none absolute left-full ml-2 rounded-ui border border-line bg-panel px-2.5 py-1 text-[13px] whitespace-nowrap text-ink opacity-0 transition-opacity duration-100 group-hover:opacity-100 group-focus-visible:opacity-100 group-aria-[current=page]:hidden named:static named:ml-0 named:border-0 named:bg-transparent named:p-0 named:text-[14px] named:text-inherit named:opacity-100 named:transition-none named:group-aria-[current=page]:block"
    >
      {children}
    </span>
  );
}

interface MenuLinkProps {
  to: string;
  end?: boolean;
  icon: LucideIcon;
  label: string;
}

function MenuLink({ to, end = false, icon: Icon, label }: MenuLinkProps) {
  return (
    <li>
      <NavLink to={to} end={end} aria-label={label} className={item}>
        <Icon size={20} aria-hidden="true" className="shrink-0" />
        <Name>{label}</Name>
      </NavLink>
    </li>
  );
}

function ThemeButton() {
  const dark = useDarkTheme();
  const label = dark ? "Use the light theme" : "Use the dark theme";
  const Icon = dark ? Sun : Moon;

  return (
    <li>
      <button
        type="button"
        aria-label={label}
        className={item}
        onClick={() => {
          setTheme(dark ? "light" : "dark");
        }}
      >
        <Icon size={20} aria-hidden="true" className="shrink-0" />
        <Name>{label}</Name>
      </button>
    </li>
  );
}

const list =
  "grid justify-items-center gap-1 named:grid-cols-1 named:justify-items-stretch named:gap-0.5";

const rootOf = ({ id }: WorkspaceMembership) => `/workspaces/${id}`;

interface MainMenuProps {
  workspace: WorkspaceMembership | undefined;
  signingOut: boolean;
  onSignOut: () => void;
}

export function MainMenu({ workspace, signingOut, onSignOut }: MainMenuProps) {
  const { demo } = useAccount();

  return (
    <div className="flex min-h-full flex-col items-center justify-between gap-4 named:items-stretch">
      <div className="grid justify-items-center gap-2 named:grid-cols-1 named:justify-items-stretch">
        <Link to="/" aria-label={config.appName} className={item}>
          <img
            src={`${import.meta.env.BASE_URL}favicon.svg`}
            alt=""
            className="size-7 shrink-0"
          />
          <span
            aria-hidden="true"
            className="hidden text-[16px] font-semibold text-white named:block"
          >
            {config.appName}
          </span>
        </Link>
        <WorkspaceSwitcher workspace={workspace} />
        {workspace !== undefined && (
          <>
            <ul className={list}>
              {demo && (
                <MenuLink
                  to={`${rootOf(workspace)}/demo`}
                  icon={FlaskConical}
                  label="Demo"
                />
              )}
              <MenuLink to={rootOf(workspace)} end icon={House} label="Overview" />
              <MenuLink
                to={`${rootOf(workspace)}/investigations`}
                icon={SearchCheck}
                label="Investigations"
              />
            </ul>
            <ul
              aria-label="Configuration"
              className={`${list} border-t border-white/20 pt-2`}
            >
              <MenuLink
                to={`${rootOf(workspace)}/integrations`}
                icon={Plug}
                label="Integrations"
              />
              <MenuLink
                to={`${rootOf(workspace)}/ai-settings`}
                icon={Sparkles}
                label="AI settings"
              />
              {!demo && canManage(workspace.role) && (
                <>
                  <MenuLink
                    to={`${rootOf(workspace)}/people`}
                    icon={Users}
                    label="People"
                  />
                  <MenuLink
                    to={`${rootOf(workspace)}/events`}
                    icon={History}
                    label="Events"
                  />
                  <MenuLink
                    to={`${rootOf(workspace)}/settings`}
                    icon={Building2}
                    label="Workspace settings"
                  />
                </>
              )}
            </ul>
          </>
        )}
      </div>
      <ul className={list}>
        <ThemeButton />
        <MenuLink to="/settings" icon={UserRound} label="Your settings" />
        <li>
          <button
            type="button"
            aria-label="Sign out"
            className={item}
            disabled={signingOut}
            onClick={onSignOut}
          >
            <LogOut size={20} aria-hidden="true" className="shrink-0" />
            <Name>Sign out</Name>
          </button>
        </li>
      </ul>
    </div>
  );
}
