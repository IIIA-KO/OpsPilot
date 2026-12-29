import type { FieldValues, Path, UseFormSetError } from "react-hook-form";
import { ApiError, messageOf } from "./errors";

// The API names what is wrong with a code, not with a field name.
export function showServerErrors<T extends FieldValues>(
  error: unknown,
  setError: UseFormSetError<T>,
  fieldsByCode: Partial<Record<string, Path<T>>>,
): void {
  const general: string[] = [];
  let focused = false;
  const problems = error instanceof ApiError ? error.problems : [];
  for (const problem of problems) {
    const field = fieldsByCode[problem.code];
    if (field === undefined) {
      general.push(problem.description);
    } else {
      setError(field, { message: problem.description }, { shouldFocus: !focused });
      focused = true;
    }
  }

  if (problems.length === 0) {
    general.push(messageOf(error));
  }

  if (general.length > 0) {
    setError("root.server", { message: general.join(" ") });
  }
}
