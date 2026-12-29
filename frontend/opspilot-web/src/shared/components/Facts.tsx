import type { ReactNode } from "react";

export function Facts({ children }: { children: ReactNode }) {
  return <dl className="border border-line bg-panel">{children}</dl>;
}

export function Fact({ name, children }: { name: string; children: ReactNode }) {
  return (
    <div className="grid gap-x-4 border-b border-line px-3.5 py-2 last:border-b-0 sm:grid-cols-[11rem_minmax(0,1fr)]">
      <dt className="text-mute">{name}</dt>
      <dd>{children}</dd>
    </div>
  );
}
