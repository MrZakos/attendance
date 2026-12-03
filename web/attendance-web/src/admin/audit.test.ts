import { describe, expect, it } from "vitest";
import en from "../i18n/en/admin.json";
import {
  actorOf,
  auditActionGroupNames,
  auditActionGroups,
  detailsOf,
  entityOf,
  isAuditAction,
  isAuditActorFilter,
} from "./audit";

const timeOf = (instant: string) => `time(${instant})`;

describe("the audit log's helpers", () => {
  it("lists every group once and every action under one group", () => {
    expect(auditActionGroupNames.toSorted()).toEqual(Object.keys(auditActionGroups).toSorted());
    const actions = Object.values(auditActionGroups).flat();
    expect(new Set(actions).size).toBe(actions.length);
    for (const action of actions) {
      const [area = "", name = ""] = action.split(".");
      expect(en.audit.actions).toHaveProperty([area, name]);
    }
  });

  it("knows the company log's actions and nothing else", () => {
    expect(isAuditAction("clock.in")).toBe(true);
    expect(isAuditAction("employees.imported")).toBe(true);
    expect(isAuditAction("shift.add")).toBe(false);
    expect(isAuditAction("demo.retired")).toBe(false);
    expect(isAuditAction(null)).toBe(false);
  });

  it("tells people, the operator and the system jobs apart", () => {
    expect(actorOf(`user:${"a".repeat(32)}`)).toEqual({ kind: "user" });
    expect(actorOf(`operator:${"b".repeat(32)}`)).toEqual({ kind: "operator" });
    expect(actorOf("system:missing-clock-out-sweep")).toEqual({
      kind: "system",
      job: "missing-clock-out-sweep",
    });
    expect(actorOf("system:something-new")).toEqual({ kind: "system", job: undefined });
    expect(actorOf("probe")).toEqual({ kind: "unknown" });
  });

  it("accepts only actor filters the server could match", () => {
    expect(isAuditActorFilter(`user:${"0123456789abcdef".repeat(2)}`)).toBe(true);
    expect(isAuditActorFilter("user:")).toBe(false);
    expect(isAuditActorFilter("admin:x")).toBe(false);
    expect(isAuditActorFilter(null)).toBe(false);
  });

  it("turns shift and employee entities into ids the pages use", () => {
    expect(entityOf("Shift/0b9f4f9e000040008000000000000021")).toEqual({
      kind: "Shift",
      id: "0b9f4f9e-0000-4000-8000-000000000021",
    });
    expect(entityOf("Employee/5e0c1b7d0000400080000000000000e1")).toEqual({
      kind: "Employee",
      id: "5e0c1b7d-0000-4000-8000-0000000000e1",
    });
    expect(entityOf("Team/7a1d0c2e0000400080000000000000a1")).toEqual({ kind: "Team" });
    expect(entityOf("Shift/not-an-id")).toEqual({ kind: "other" });
  });

  it("lists the recorded fields as text, with times through the given formatter", () => {
    expect(
      detailsOf(
        {
          Name: "Bar",
          Count: 3,
          Done: true,
          Missing: null,
          At: "2026-11-30T07:00:00Z",
          Local: "2026-11-30T08:00:00.1234567+01:00",
          Day: "2026-11-30",
          Wrong: "2026-13-45T25:00Z",
          Before: { Start: "2026-11-30T07:30:00Z", End: null },
          Ids: ["a", "b"],
          None: [],
          Empty: {},
        },
        timeOf,
      ),
    ).toEqual([
      { name: "Name", value: "Bar" },
      { name: "Count", value: "3" },
      { name: "Done", value: "true" },
      { name: "Missing", value: "–" },
      { name: "At", value: "time(2026-11-30T07:00:00Z)" },
      { name: "Local", value: "time(2026-11-30T08:00:00.1234567+01:00)" },
      { name: "Day", value: "2026-11-30" },
      { name: "Wrong", value: "2026-13-45T25:00Z" },
      { name: "Before", value: "Start: time(2026-11-30T07:30:00Z); End: –" },
      { name: "Ids", value: "a, b" },
      { name: "None", value: "–" },
      { name: "Empty", value: "–" },
    ]);
    expect(detailsOf(["a"], timeOf)).toEqual([]);
    expect(detailsOf(null, timeOf)).toEqual([]);
  });
});
