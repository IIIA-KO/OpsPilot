import type { LucideIcon } from "lucide-react";

interface PanelToggleProps {
  name: string;
  open: boolean;
  onToggle: () => void;
  icon: LucideIcon;
}

export function PanelToggle({ name, open, onToggle, icon: Icon }: PanelToggleProps) {
  return (
    <button
      type="button"
      aria-label={name}
      aria-expanded={open}
      title={`${open ? "Hide" : "Show"} ${name.toLowerCase()}`}
      onClick={onToggle}
      className="grid size-9 shrink-0 place-items-center rounded-ui text-mute transition-colors duration-150 hover:bg-soft hover:text-ink aria-expanded:text-accent pointer-coarse:size-11"
    >
      <Icon size={18} aria-hidden="true" />
    </button>
  );
}
