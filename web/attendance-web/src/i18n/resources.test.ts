import { describe, expect, it } from "vitest";
import { namespaces, resources } from "./resources";

function leaves(value: unknown, prefix = ""): [string, unknown][] {
  if (typeof value !== "object" || value === null) {
    return [[prefix, value]];
  }

  return Object.entries(value).flatMap(([key, child]) =>
    leaves(child, prefix === "" ? key : `${prefix}.${key}`),
  );
}

describe.each(namespaces)("the %s texts", (namespace) => {
  const german = leaves(resources["de-CH"][namespace]);
  const english = leaves(resources.en[namespace]);

  it("have the same keys in German and English", () => {
    expect(german.map(([key]) => key).toSorted()).toEqual(english.map(([key]) => key).toSorted());
  });

  it("are all filled in", () => {
    for (const [key, text] of [...german, ...english]) {
      expect(typeof text === "string" && text.trim().length > 0, key).toBe(true);
    }
  });

  it("use the same placeholders in both languages", () => {
    const placeholders = new Map(
      english.map(([key, text]) => [
        key,
        String(text)
          .match(/{{\w+}}/g)
          ?.toSorted() ?? [],
      ]),
    );
    for (const [key, text] of german) {
      expect(
        String(text)
          .match(/{{\w+}}/g)
          ?.toSorted() ?? [],
        key,
      ).toEqual(placeholders.get(key));
    }
  });

  it("write German the Swiss way, without the sharp s", () => {
    for (const [key, text] of german) {
      expect(String(text), key).not.toContain("ß");
    }
  });
});
