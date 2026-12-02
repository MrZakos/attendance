import { afterEach, describe, expect, it, vi } from "vitest";
import { createPasskey, PasskeyCancelled, PasskeyExists, PasskeyUnavailable } from "./webauthn";

const creationOptions = {
  challenge: "Y2hhbGxlbmdl",
  rp: { name: "Attendance" },
  user: { id: "dXNlcg", name: "anna@muster", displayName: "Anna Muster" },
};

const fakePublicKeyCredential = Object.assign(() => undefined, {
  parseCreationOptionsFromJSON: (options: unknown) => options,
  parseRequestOptionsFromJSON: (options: unknown) => options,
});

function browserRefusingWith(name: string) {
  vi.stubGlobal("PublicKeyCredential", fakePublicKeyCredential);
  Object.defineProperty(navigator, "credentials", {
    configurable: true,
    value: { create: () => Promise.reject(new DOMException("Refused.", name)) },
  });
}

afterEach(() => {
  vi.unstubAllGlobals();
});

describe("a passkey the browser refuses", () => {
  it("counts as not used when the person cancels", async () => {
    browserRefusingWith("NotAllowedError");

    await expect(createPasskey(creationOptions)).rejects.toBeInstanceOf(PasskeyCancelled);
  });

  it("says so when the device already holds one of the person's passkeys", async () => {
    browserRefusingWith("InvalidStateError");

    await expect(createPasskey(creationOptions)).rejects.toBeInstanceOf(PasskeyExists);
  });

  it("counts any other refusal as a browser that cannot use passkeys, not as the network", async () => {
    browserRefusingWith("SecurityError");

    await expect(createPasskey(creationOptions)).rejects.toBeInstanceOf(PasskeyUnavailable);
  });
});
