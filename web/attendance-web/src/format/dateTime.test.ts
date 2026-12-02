import { describe, expect, it } from "vitest";
import { formatDateTime } from "./dateTime";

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
