import { createInstance, type i18n } from "i18next";
import { initReactI18next } from "react-i18next";
import {
  defaultLanguage,
  isLanguage,
  languages,
  namespaces,
  resources,
  type Language,
} from "./resources";

export function createI18n(language: Language, onChange?: (language: Language) => void): i18n {
  const instance = createInstance();
  void instance.use(initReactI18next).init({
    resources,
    lng: language,
    fallbackLng: defaultLanguage,
    supportedLngs: languages,
    ns: namespaces,
    defaultNS: "common",
    interpolation: { escapeValue: false },
    initAsync: false,
  });
  instance.on("languageChanged", (changed) => {
    if (isLanguage(changed)) {
      onChange?.(changed);
    }
  });
  return instance;
}
