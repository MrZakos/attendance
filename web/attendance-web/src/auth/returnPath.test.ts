import { describe, expect, it } from "vitest";
import { safeReturnPath, signInLocation } from "./returnPath";

const origin = "http://localhost:3000";

describe("the return path after sign-in", () => {
  it.each([
    ["/about", "/about"],
    ["/timesheet?view=week&date=2026-12-02#today", "/timesheet?view=week&date=2026-12-02#today"],
  ])("keeps the app path %s", (value, expected) => {
    expect(safeReturnPath(value, origin)).toBe(expected);
  });

  it.each([
    [null],
    [""],
    ["https://evil.example/"],
    ["//evil.example/"],
    ["/\\evil.example/"],
    ["/\t/evil.example/"],
    ["/.//evil.example"],
    ["/%2e//evil.example"],
    ["/x/..//evil.example"],
    ["/./\\evil.example"],
    ["/sign-in"],
    ["/sign-in?returnTo=/about"],
  ])("refuses %j and returns to the start page", (value) => {
    expect(safeReturnPath(value, origin)).toBe("/");
  });

  it("carries the path through the sign-in address", () => {
    expect(signInLocation("/about?x=1")).toBe("/sign-in?returnTo=%2Fabout%3Fx%3D1");
    expect(signInLocation("/")).toBe("/sign-in");
  });
});
