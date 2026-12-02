import { describe, expect, it } from "vitest";
import { failureOf, knownCode, readProblem, retryAfterSeconds } from "./problems";

describe("problem answers", () => {
  it("are read from the API's problem documents", () => {
    expect(readProblem({ code: "invalid-credentials", status: 401, title: "No" })).toEqual({
      code: "invalid-credentials",
      status: 401,
      title: "No",
    });
    expect(readProblem({ title: "no code" })).toBeUndefined();
    expect(readProblem("text")).toBeUndefined();
  });

  it("only name codes that have a message", () => {
    expect(knownCode("company-suspended")).toBe("company-suspended");
    expect(knownCode("never-heard-of")).toBeUndefined();
    expect(knownCode("toString")).toBeUndefined();
    expect(knownCode(undefined)).toBeUndefined();
  });

  it("read Retry-After as whole seconds only", () => {
    expect(retryAfterSeconds(new Response(null, { headers: { "Retry-After": "12" } }))).toBe(12);
    expect(
      retryAfterSeconds(
        new Response(null, { headers: { "Retry-After": "Wed, 02 Dec 2026 10:00:00 GMT" } }),
      ),
    ).toBeUndefined();
    expect(retryAfterSeconds(new Response(null))).toBeUndefined();
  });

  it("become a failure with the status, the code and the wait", () => {
    const response = new Response(null, { status: 429, headers: { "Retry-After": "30" } });
    expect(failureOf(response, { code: "rate-limited" })).toEqual({
      kind: "problem",
      status: 429,
      code: "rate-limited",
      retryAfterSeconds: 30,
    });
  });
});
