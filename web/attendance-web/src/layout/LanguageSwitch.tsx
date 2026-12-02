import Translate from "@mui/icons-material/Translate";
import Button from "@mui/material/Button";
import Menu from "@mui/material/Menu";
import MenuItem from "@mui/material/MenuItem";
import { useId, useState } from "react";
import { useTranslation } from "react-i18next";
import {
  defaultLanguage,
  isLanguage,
  languages,
  nativeNames,
  shortNames,
  type Language,
} from "../i18n/resources";

export function LanguageSwitch() {
  const { t, i18n } = useTranslation();
  const [anchor, setAnchor] = useState<HTMLElement | null>(null);
  const menuId = useId();
  const current = isLanguage(i18n.language) ? i18n.language : defaultLanguage;

  const choose = (language: Language) => {
    setAnchor(null);
    void i18n.changeLanguage(language);
  };

  return (
    <>
      <Button
        color="inherit"
        startIcon={<Translate />}
        aria-label={t("language.choose", {
          short: shortNames[current],
          language: nativeNames[current],
        })}
        aria-haspopup="menu"
        aria-controls={anchor === null ? undefined : menuId}
        aria-expanded={anchor === null ? undefined : "true"}
        onClick={(event) => setAnchor(event.currentTarget)}
      >
        {shortNames[current]}
      </Button>
      <Menu id={menuId} anchorEl={anchor} open={anchor !== null} onClose={() => setAnchor(null)}>
        {languages.map((language) => (
          <MenuItem
            key={language}
            lang={language}
            selected={language === current}
            onClick={() => choose(language)}
          >
            {nativeNames[language]}
          </MenuItem>
        ))}
      </Menu>
    </>
  );
}
