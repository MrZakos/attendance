import { describe, expect, it } from "vitest";
import { addDays, daysOf, isCalendarDate, movePeriod, periodOf, todayIn } from "./calendar";

describe("calendar days", () => {
  it("are real dates only", () => {
    expect(isCalendarDate("2028-02-29")).toBe(true);
    expect(isCalendarDate("2026-02-29")).toBe(false);
    expect(isCalendarDate("2026-13-01")).toBe(false);
    expect(isCalendarDate("1.12.2026")).toBe(false);
    expect(isCalendarDate(null)).toBe(false);
    expect(isCalendarDate("9999-12-31")).toBe(false);
    expect(isCalendarDate("0026-12-01")).toBe(false);
  });

  it("count across months and years", () => {
    expect(addDays("2026-12-31", 1)).toBe("2027-01-01");
    expect(addDays("2026-03-01", -1)).toBe("2026-02-28");
  });

  it("start with today in the company's zone, not the browser's", () => {
    const lateEveningInUtc = new Date("2026-12-02T23:30:00Z");
    expect(todayIn("Europe/Zurich", lateEveningInUtc)).toBe("2026-12-03");
    expect(todayIn("America/New_York", lateEveningInUtc)).toBe("2026-12-02");
  });
});

describe("a timesheet period", () => {
  it("is a week from Monday to Sunday", () => {
    expect(periodOf("week", "2026-12-02")).toEqual({ from: "2026-11-30", to: "2026-12-06" });
    expect(periodOf("week", "2026-12-06")).toEqual({ from: "2026-11-30", to: "2026-12-06" });
    expect(periodOf("week", "2026-11-30")).toEqual({ from: "2026-11-30", to: "2026-12-06" });
  });

  it("is a whole month, leap February included", () => {
    expect(periodOf("month", "2026-12-17")).toEqual({ from: "2026-12-01", to: "2026-12-31" });
    expect(periodOf("month", "2028-02-10")).toEqual({ from: "2028-02-01", to: "2028-02-29" });
  });

  it("moves by its own length", () => {
    expect(movePeriod("day", "2026-12-31", 1)).toBe("2027-01-01");
    expect(movePeriod("week", "2026-12-02", -1)).toBe("2026-11-25");
    expect(movePeriod("month", "2026-03-31", -1)).toBe("2026-02-01");
  });

  it("lists every day it holds", () => {
    expect(daysOf(periodOf("week", "2026-12-02"))).toHaveLength(7);
    expect(daysOf({ from: "2026-10-24", to: "2026-10-26" })).toEqual([
      "2026-10-24",
      "2026-10-25",
      "2026-10-26",
    ]);
  });
});
