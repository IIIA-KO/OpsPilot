import type { ReactNode } from "react";
import { SectionNav, type SectionLink } from "./SectionNav";

interface WithOutlineProps {
  label: string;
  items: SectionLink[];
  children: ReactNode;
}

// The text is a container of its own, because the outline takes a part of the width.
export function WithOutline({ label, items, children }: WithOutlineProps) {
  return (
    <div className="grid gap-x-8 gap-y-6 @min-[48rem]:grid-cols-[11rem_minmax(0,1fr)]">
      <SectionNav label={label} items={items} />
      <div className="@container min-w-0">{children}</div>
    </div>
  );
}
