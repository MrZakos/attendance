import type { ApiClient } from "../api/client";
import { createPasskey, PasskeyCancelled, PasskeyExists, PasskeyUnavailable } from "./webauthn";
import { withReauthentication, type Reauthenticate } from "./withReauthentication";

export type PasskeyMessage = "passkeyCancelled" | "passkeyUnsupported" | "passkeyExists";

export function passkeyMessageOf(error: unknown): PasskeyMessage | undefined {
  if (error instanceof PasskeyCancelled) {
    return "passkeyCancelled";
  }

  if (error instanceof PasskeyUnavailable) {
    return "passkeyUnsupported";
  }

  return error instanceof PasskeyExists ? "passkeyExists" : undefined;
}

export function nextPasskeyName(
  existing: readonly (string | null | undefined)[],
  nameFor: (number: number) => string,
): string {
  const taken = new Set(existing);
  let number = 1;
  while (taken.has(nameFor(number))) {
    number += 1;
  }

  return nameFor(number);
}

export function addPasskey(api: ApiClient, reauthenticate: Reauthenticate, name: string) {
  return withReauthentication(reauthenticate, async () => {
    const options = await api.POST("/auth/passkeys/creation-options");
    if (options.data === undefined) {
      return options;
    }

    const credential = await createPasskey(options.data);
    return api.POST("/auth/passkeys", { body: { credential, name } });
  });
}
