import { useState } from "react";

const keyOf = (name: string) => `opspilot.panel.${name}`;

function read(name: string, openAtFirst: boolean): boolean {
  try {
    const stored = localStorage.getItem(keyOf(name));

    return stored === null ? openAtFirst : stored === "open";
  } catch {
    return openAtFirst;
  }
}

export function usePanel(name: string, openAtFirst: boolean) {
  const [open, setOpen] = useState(() => read(name, openAtFirst));
  const toggle = () => {
    setOpen(!open);
    try {
      localStorage.setItem(keyOf(name), open ? "closed" : "open");
    } catch {
      // A browser without storage keeps the choice until the page is closed.
    }
  };

  return [open, toggle] as const;
}
