import { defaultLanguage, isLanguage, type Language } from "./resources";

const storageKey = "attendance.language";

export type LanguageStore = Pick<Storage, "getItem" | "setItem">;

export function preferredLanguage(stored: string | null, browser: readonly string[]): Language {
  if (isLanguage(stored)) {
    return stored;
  }

  for (const tag of browser) {
    const primary = tag.toLowerCase().split("-")[0];
    if (primary === "de") {
      return "de-CH";
    }

    if (primary === "en") {
      return "en";
    }
  }

  return defaultLanguage;
}

export function browserStorage(): Storage | undefined {
  try {
    return window.localStorage;
  } catch {
    return undefined;
  }
}

export function storedLanguage(storage: LanguageStore | undefined): string | null {
  try {
    return storage?.getItem(storageKey) ?? null;
  } catch {
    return null;
  }
}

export function rememberLanguage(storage: LanguageStore | undefined, language: Language): void {
  try {
    storage?.setItem(storageKey, language);
  } catch {
    return;
  }
}
