import { useTranslation } from "react-i18next";
import { PageTabs } from "../layout/PageTabs";

export function AdminTabs() {
  const { t } = useTranslation("admin");

  return (
    <PageTabs
      label={t("tabs.label")}
      pages={[
        { to: "/admin/employees", label: t("tabs.employees") },
        { to: "/admin/teams", label: t("tabs.teams") },
        { to: "/admin/import", label: t("tabs.import") },
        { to: "/admin/payroll", label: t("tabs.payroll") },
        { to: "/admin/audit", label: t("tabs.audit") },
        { to: "/admin/settings", label: t("tabs.settings") },
      ]}
    />
  );
}
