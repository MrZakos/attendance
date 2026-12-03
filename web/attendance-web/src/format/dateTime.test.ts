import { describe, expect, it, vi } from "vitest";
import { formatDateTime, formatTime, formatWallTime, shownTimeZone, wallTime } from "./dateTime";

describe("the zone times are shown in", () => {
  it("is the company's zone when the browser knows it", () => {
    expect(shownTimeZone("Europe/Berlin", "Europe/Zurich")).toBe("Europe/Berlin");
  });

  it("falls back when the browser does not know the zone, instead of failing", () => {
    expect(shownTimeZone("Mars/Olympus_Mons", "Europe/Zurich")).toBe("Europe/Zurich");
  });
});

describe("a moment in the hour that repeats when the clocks go back", () => {
  it("names its offset, since the time alone could mean two moments", () => {
    expect(formatTime("2026-10-25T00:30:00Z", "Europe/Zurich", "de-CH")).toBe("02:30 GMT+2");
    expect(formatTime("2026-10-25T01:30:00Z", "Europe/Zurich", "de-CH")).toBe("02:30 GMT+1");
    expect(formatTime("2026-10-25T03:30:00Z", "Europe/Zurich", "de-CH")).toBe("04:30");
  });
});

describe("the wall time of a moment in the company's zone", () => {
  it("is the local date and time a manager would type", () => {
    expect(wallTime("2026-12-03T07:05:00Z", "Europe/Zurich")).toBe("2026-12-03T08:05");
  });

  it("is the same for both moments of the hour that repeats", () => {
    expect(wallTime("2026-10-25T00:30:00Z", "Europe/Zurich")).toBe("2026-10-25T02:30");
    expect(wallTime("2026-10-25T01:30:00Z", "Europe/Zurich")).toBe("2026-10-25T02:30");
  });

  it("is written the way the language writes times", () => {
    expect(formatWallTime("2026-03-29T02:30", "de-CH")).toBe("02:30");
    expect(formatWallTime("2026-03-29T02:30", "en")).toMatch(/^2:30\sAM$/);
  });

  it("is kept in the hours the clocks skip and repeat, even in a browser on Zurich's rules", () => {
    vi.stubEnv("TZ", "Europe/Berlin");

    expect(new Date(2026, 2, 29, 2, 30).getHours()).toBe(3);
    expect(formatWallTime("2026-03-29T02:30", "de-CH")).toBe("02:30");
    expect(formatWallTime("2026-10-25T02:30", "de-CH")).toBe("02:30");
    expect(wallTime("2026-10-25T01:30:00Z", "Europe/Zurich")).toBe("2026-10-25T02:30");
  });
});

describe("a moment shown to people", () => {
  it("uses the company's zone, not the browser's", () => {
    expect(formatDateTime("2026-07-01T06:30:00Z", "Europe/Zurich", "de-CH")).toContain("08:30");
    expect(formatDateTime("2026-12-01T06:30:00Z", "Europe/Zurich", "de-CH")).toContain("07:30");
    expect(formatDateTime("2026-07-01T06:30:00Z", "America/New_York", "en")).toContain("2:30");
  });

  it("writes the date the way the language does", () => {
    expect(formatDateTime("2026-07-01T06:30:00Z", "Europe/Zurich", "de-CH")).toContain(
      "01.07.2026",
    );
    expect(formatDateTime("2026-07-01T06:30:00Z", "Europe/Zurich", "en")).toContain("2026");
  });
});
