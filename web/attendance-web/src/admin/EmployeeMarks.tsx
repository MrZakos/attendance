import Block from "@mui/icons-material/Block";
import CheckCircleOutlined from "@mui/icons-material/CheckCircleOutlined";
import HourglassEmptyOutlined from "@mui/icons-material/HourglassEmptyOutlined";
import WarningAmberOutlined from "@mui/icons-material/WarningAmberOutlined";
import Chip from "@mui/material/Chip";
import Stack from "@mui/material/Stack";
import { useTranslation } from "react-i18next";
import { statesDisagree, type Employee } from "./employees";

export function EmployeeMarks({ employee }: { employee: Employee }) {
  const { t } = useTranslation("admin");
  const active = employee.status === "Active";

  return (
    <Stack direction="row" useFlexGap sx={{ gap: 0.75, flexWrap: "wrap" }}>
      <Chip
        size="small"
        variant="outlined"
        color={active ? "success" : "default"}
        icon={active ? <CheckCircleOutlined /> : <Block />}
        label={active ? t("employees.active") : t("employees.inactive")}
      />
      {!employee.activated && (
        <Chip
          size="small"
          variant="outlined"
          color="info"
          icon={<HourglassEmptyOutlined />}
          label={t("employees.pending")}
        />
      )}
      {statesDisagree(employee) && (
        <Chip
          size="small"
          variant="outlined"
          color="warning"
          icon={<WarningAmberOutlined />}
          label={t("employees.mismatch")}
        />
      )}
    </Stack>
  );
}
