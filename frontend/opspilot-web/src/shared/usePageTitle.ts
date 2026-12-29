import { useEffect } from "react";
import { config } from "../config";

export function usePageTitle(title: string): void {
  useEffect(() => {
    document.title = `${title} | ${config.appName}`;
  }, [title]);
}
