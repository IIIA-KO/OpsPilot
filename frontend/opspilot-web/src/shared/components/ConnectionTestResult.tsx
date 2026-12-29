import type { TestOutcome } from "../api/connectionTest";
import { Notice } from "./Notice";

interface ConnectionTestResultProps {
  test: TestOutcome | undefined;
  source: string;
}

export function ConnectionTestResult({ test, source }: ConnectionTestResultProps) {
  switch (test?.status) {
    case undefined:
      return null;
    case "successful":
      return (
        <Notice tone="good">
          Connection works. {source} answered in {test.durationMs} ms.
        </Notice>
      );
    case "failed":
      return (
        <Notice tone="bad">
          Connection failed. {test.message ?? "The server gave no reason."}
        </Notice>
      );
    case "notStarted":
      return <Notice tone="warn">The connection was not tested. {test.message}</Notice>;
  }
}
