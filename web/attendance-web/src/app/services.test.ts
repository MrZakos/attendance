import { describe, expect, it } from "vitest";
import { FailureError } from "../api/problems";
import { worthRetrying } from "./services";

const answered = (status: number) =>
  new FailureError({ kind: "problem", status, code: undefined, retryAfterSeconds: undefined });

describe("a failed read", () => {
  it("is retried once when the network or the server may recover", () => {
    expect(worthRetrying(0, new TypeError("Failed to fetch"))).toBe(true);
    expect(worthRetrying(0, answered(503))).toBe(true);
    expect(worthRetrying(0, answered(429))).toBe(true);
    expect(worthRetrying(1, answered(503))).toBe(false);
  });

  it("is not retried when the answer will not change", () => {
    expect(worthRetrying(0, answered(403))).toBe(false);
    expect(worthRetrying(0, answered(404))).toBe(false);
  });
});
