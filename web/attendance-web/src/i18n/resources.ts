import deAdmin from "./de-CH/admin.json";
import deAuth from "./de-CH/auth.json";
import deClock from "./de-CH/clock.json";
import deCommon from "./de-CH/common.json";
import dePlatform from "./de-CH/platform.json";
import deProblems from "./de-CH/problems.json";
import deTeam from "./de-CH/team.json";
import enAdmin from "./en/admin.json";
import enAuth from "./en/auth.json";
import enClock from "./en/clock.json";
import enCommon from "./en/common.json";
import enPlatform from "./en/platform.json";
import enProblems from "./en/problems.json";
import enTeam from "./en/team.json";

export const languages = ["de-CH", "en"] as const;

export type Language = (typeof languages)[number];

export const defaultLanguage: Language = "de-CH";

export const nativeNames: Record<Language, string> = { "de-CH": "Deutsch", en: "English" };

export const shortNames: Record<Language, string> = { "de-CH": "DE", en: "EN" };

export const namespaces = [
  "common",
  "auth",
  "problems",
  "platform",
  "clock",
  "team",
  "admin",
] as const;

export const resources = {
  "de-CH": {
    common: deCommon,
    auth: deAuth,
    problems: deProblems,
    platform: dePlatform,
    clock: deClock,
    team: deTeam,
    admin: deAdmin,
  },
  en: {
    common: enCommon,
    auth: enAuth,
    problems: enProblems,
    platform: enPlatform,
    clock: enClock,
    team: enTeam,
    admin: enAdmin,
  },
} as const;

export function isLanguage(value: unknown): value is Language {
  return typeof value === "string" && (languages as readonly string[]).includes(value);
}

declare module "i18next" {
  interface CustomTypeOptions {
    defaultNS: "common";
    resources: (typeof resources)["en"];
  }
}
