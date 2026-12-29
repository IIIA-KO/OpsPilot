import { useCallback } from "react";
import { useSearchParams } from "react-router";

// A value in the address, so that a link shows someone else the same thing.
export function useSearchParam(name: string) {
  const [params, setParams] = useSearchParams();
  const change = useCallback(
    (value: string | null, resets: string[] = []) => {
      setParams(
        (current) => {
          const next = new URLSearchParams(current);
          for (const key of [name, ...resets]) {
            next.delete(key);
          }

          if (value !== null && value !== "") {
            next.set(name, value);
          }

          return next;
        },
        { replace: true, preventScrollReset: true },
      );
    },
    [name, setParams],
  );

  return [params.get(name), change] as const;
}

export function keepSearch(search: string, names: string[]): string {
  const current = new URLSearchParams(search);
  const kept = new URLSearchParams();
  for (const name of names) {
    const value = current.get(name);
    if (value !== null) {
      kept.set(name, value);
    }
  }

  return kept.size > 0 ? `?${kept.toString()}` : "";
}
