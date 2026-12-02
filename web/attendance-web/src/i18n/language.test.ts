import { describe, expect, it } from "vitest";
import {
  preferredLanguage,
  rememberLanguage,
  storedLanguage,
  type LanguageStore,
} from "./language";

describe("the first language", () => {
  it("is the one the person chose before", () => {
    expect(preferredLanguage("en", ["de-CH"])).toBe("en");
    expect(preferredLanguage("de-CH", ["en-US"])).toBe("de-CH");
  });

  it("follows the browser's first German or English language", () => {
    expect(preferredLanguage(null, ["en-GB", "de-CH"])).toBe("en");
    expect(preferredLanguage(null, ["fr-CH", "de-DE", "en"])).toBe("de-CH");
    expect(preferredLanguage(null, ["it-CH", "EN-us"])).toBe("en");
  });

  it("is German for browsers in other languages", () => {
    expect(preferredLanguage(null, ["fr-CH", "it-CH"])).toBe("de-CH");
    expect(preferredLanguage(null, [])).toBe("de-CH");
  });

  it("ignores a stored value that is not a supported language", () => {
    expect(preferredLanguage("fr", ["en"])).toBe("en");
  });
});

describe("the remembered language", () => {
  it("round-trips through storage", () => {
    rememberLanguage(window.localStorage, "en");
    expect(storedLanguage(window.localStorage)).toBe("en");
  });

  it("is simply absent when storage is unavailable or refuses", () => {
    const refusing: LanguageStore = {
      getItem: () => {
        throw new Error("blocked");
      },
      setItem: () => {
        throw new Error("blocked");
      },
    };

    expect(() => rememberLanguage(refusing, "en")).not.toThrow();
    expect(storedLanguage(refusing)).toBeNull();
    expect(storedLanguage(undefined)).toBeNull();
  });
});
