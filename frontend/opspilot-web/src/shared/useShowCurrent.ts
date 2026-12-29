import { useEffect, useRef } from "react";

export function useShowCurrent(current: string | undefined) {
  const bar = useRef<HTMLElement>(null);
  useEffect(() => {
    const link = bar.current?.querySelector<HTMLElement>("[aria-current]");
    if (bar.current && link) {
      bar.current.scrollLeft = link.offsetLeft - 20;
    }
  }, [current]);

  return bar;
}
