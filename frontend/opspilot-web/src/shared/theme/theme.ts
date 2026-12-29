import { useSyncExternalStore } from "react";

export type ThemeChoice = "system" | "light" | "dark";

const storageKey = "opspilot.theme";
const darkQuery = "(prefers-color-scheme: dark)";
const listeners = new Set<() => void>();

function read(): ThemeChoice {
  try {
    const stored = localStorage.getItem(storageKey);

    return stored === "light" || stored === "dark" ? stored : "system";
  } catch {
    return "system";
  }
}

let choice: ThemeChoice = read();

const isDark = () =>
  choice === "dark" || (choice === "system" && matchMedia(darkQuery).matches);

function apply(): void {
  document.documentElement.dataset.theme = isDark() ? "dark" : "light";
  listeners.forEach((listener) => {
    listener();
  });
}

export function startTheme(): void {
  apply();
  matchMedia(darkQuery).addEventListener("change", apply);
}

export function setTheme(next: ThemeChoice): void {
  choice = next;
  try {
    localStorage.setItem(storageKey, next);
  } catch {
    // A browser without storage keeps the choice until the page is closed.
  }

  apply();
}

function subscribe(listener: () => void): () => void {
  listeners.add(listener);

  return () => {
    listeners.delete(listener);
  };
}

export function useTheme(): ThemeChoice {
  return useSyncExternalStore(subscribe, () => choice);
}

export function useDarkTheme(): boolean {
  return useSyncExternalStore(subscribe, isDark);
}
