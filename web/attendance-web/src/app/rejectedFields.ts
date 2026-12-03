import type { FieldValues, Path, UseFormSetError } from "react-hook-form";
import { readProblem } from "../api/problems";

export function markRejectedFields<T extends FieldValues>(
  body: unknown,
  fields: readonly Path<T>[],
  setError: UseFormSetError<T>,
): boolean {
  const rejected = Object.keys(readProblem(body)?.errors ?? {});
  const known = fields.filter((field) => rejected.includes(field));
  for (const [index, field] of known.entries()) {
    setError(field, { type: "server" }, { shouldFocus: index === 0 });
  }

  return known.length > 0;
}
