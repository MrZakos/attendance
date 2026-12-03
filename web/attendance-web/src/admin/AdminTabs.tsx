import { useTranslation } from "react-i18next";
import { PageTabs } from "../layout/PageTabs";

export function AdminTabs() {
  const { t } = useTranslation("admin");

  return (
    <PageTabs
      label={t("tabs.label")}
      pages={[
        { to: "/admin/employees", label: t("tabs.employees") },
        { to: "/admin/import", label: t("tabs.import") },
      ]}
    />
  );
}
