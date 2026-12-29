import type { QueryClient, QueryKey } from "@tanstack/react-query";
import { ApiError, messageOf } from "./errors";

export interface ConnectionTest {
  status: "successful" | "failed";
  testedAt: string;
  durationMs: number;
  errorCode: string | null;
  message: string | null;
}

export type TestOutcome = ConnectionTest | { status: "notStarted"; message: string };

// The connection is saved already, so a test that cannot start is shown and does not fail the save.
export async function recordTest(
  client: QueryClient,
  queryKey: QueryKey,
  run: () => Promise<ConnectionTest>,
): Promise<void> {
  let outcome: TestOutcome;
  try {
    outcome = await run();
  } catch (error) {
    if (error instanceof ApiError && error.kind === "unauthorized") {
      throw error;
    }

    outcome = { status: "notStarted", message: messageOf(error) };
  }

  client.setQueryData<TestOutcome>(queryKey, outcome);
}
