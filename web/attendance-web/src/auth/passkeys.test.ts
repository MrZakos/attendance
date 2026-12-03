import { describe, expect, it } from "vitest";
import { nextPasskeyName } from "./passkeys";

const nameFor = (number: number) => `Passkey ${number}`;

describe("a new passkey's name", () => {
  it("starts at 1", () => {
    expect(nextPasskeyName([], nameFor)).toBe("Passkey 1");
  });

  it("takes the first number no other passkey uses", () => {
    expect(nextPasskeyName(["Passkey 1", "Passkey 3"], nameFor)).toBe("Passkey 2");
    expect(nextPasskeyName(["Passkey 2", null, "Laptop"], nameFor)).toBe("Passkey 1");
    expect(nextPasskeyName(["Passkey 2", "Passkey 1"], nameFor)).toBe("Passkey 3");
  });
});
