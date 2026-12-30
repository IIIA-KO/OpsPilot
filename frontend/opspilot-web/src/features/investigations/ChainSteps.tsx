import type { ReactNode } from "react";

export function ChainSteps({ children }: { children: ReactNode }) {
  return <ol className="grid max-w-[72ch]">{children}</ol>;
}

// The line leads from each step to the one that explains it. The filled point is the end of the chain.
export function ChainStep({ children }: { children: ReactNode }) {
  return (
    <li className="relative grid gap-1 pb-4 pl-7 before:absolute before:top-3 before:-bottom-3 before:left-[5px] before:w-0.5 before:bg-line after:absolute after:top-[5px] after:left-0 after:size-3 after:rounded-full after:border-2 after:border-accent after:bg-canvas last:pb-0 last:before:hidden last:after:bg-accent">
      {children}
    </li>
  );
}
