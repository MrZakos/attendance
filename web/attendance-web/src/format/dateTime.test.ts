import { describe, expect, it } from "vitest";
import { formatDateTime, formatTime, shownTimeZone } from "./dateTime";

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
