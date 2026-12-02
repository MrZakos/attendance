import { readProblem } from "../api/problems";

export type Reauthenticate = () => Promise<boolean>;

export const reauthenticationRequired = "reauthentication-required";

export async function withReauthentication<T extends { error?: unknown; response: Response }>(
  reauthenticate: Reauthenticate,
  call: () => Promise<T>,
): Promise<T> {
  const first = await call();
  if (
    first.response.status !== 403 ||
    readProblem(first.error)?.code !== reauthenticationRequired
  ) {
    return first;
  }

  return (await reauthenticate()) ? call() : first;
}
