import { useTranslation } from "react-i18next";
import { PageTabs } from "../layout/PageTabs";

export function TeamTabs() {
  const { t } = useTranslation("team");

  return (
    <PageTabs
      label={t("tabs.label")}
      pages={[
        { to: "/team/presence", label: t("tabs.presence") },
        { to: "/team/shifts", label: t("tabs.shifts") },
      ]}
    />
  );
}
