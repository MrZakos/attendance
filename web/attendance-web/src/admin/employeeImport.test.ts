import { describe, expect, it } from "vitest";
import { largestImport, readImportFile, rejectionOf } from "./employeeImport";

describe("the import helpers", () => {
  it("read a UTF-8 file, dropping the byte order mark", async () => {
    const file = new Blob([new Uint8Array([0xef, 0xbb, 0xbf, 0x4d, 0xc3, 0xbc])]);

    expect(await readImportFile(file)).toEqual({ kind: "read", text: "Mü" });
  });

  it("accept a file of exactly 1 MB", async () => {
    const file = new Blob(["x".repeat(largestImport)]);

    expect((await readImportFile(file)).kind).toBe("read");
  });

  it("keep lines in order and a key without a line apart", () => {
    expect(
      rejectionOf({
        errors: { "line 10: team": ["unknown"], "line 9: displayName": ["invalid"], other: ["x"] },
      }),
    ).toEqual({
      lines: [
        { line: undefined, problems: [{ field: "other", codes: ["x"] }] },
        { line: 9, problems: [{ field: "displayName", codes: ["invalid"] }] },
        { line: 10, problems: [{ field: "team", codes: ["unknown"] }] },
      ],
      unknownTeams: [],
    });
  });

  it("read nothing from a body that is not a problem", () => {
    expect(rejectionOf("oops")).toEqual({ lines: [], unknownTeams: [] });
  });
});
