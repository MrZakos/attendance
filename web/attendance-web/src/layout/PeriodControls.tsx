import ChevronLeft from "@mui/icons-material/ChevronLeft";
import ChevronRight from "@mui/icons-material/ChevronRight";
import Button from "@mui/material/Button";
import IconButton from "@mui/material/IconButton";
import Stack from "@mui/material/Stack";
import ToggleButton from "@mui/material/ToggleButton";
import ToggleButtonGroup from "@mui/material/ToggleButtonGroup";
import { useTranslation } from "react-i18next";
import {
  isPeriodView,
  movePeriod,
  periodViews,
  todayIn,
  type PeriodView,
} from "../format/calendar";

export function PeriodControls({
  view,
  views = periodViews,
  date,
  zone,
  onChange,
}: {
  view: PeriodView;
  views?: readonly PeriodView[];
  date: string;
  zone: string;
  onChange: (view: PeriodView, date: string) => void;
}) {
  const { t } = useTranslation();

  return (
    <Stack
      direction="row"
      useFlexGap
      sx={{ gap: 1.5, flexWrap: "wrap", alignItems: "center", justifyContent: "space-between" }}
    >
      {views.length > 1 && (
        <ToggleButtonGroup
          exclusive
          size="small"
          value={view}
          aria-label={t("period.view")}
          onChange={(_, chosen: unknown) => {
            if (typeof chosen === "string" && isPeriodView(chosen)) {
              onChange(chosen, date);
            }
          }}
        >
          {views.map((option) => (
            <ToggleButton key={option} value={option} sx={{ px: 2 }}>
              {t(`period.${option}`)}
            </ToggleButton>
          ))}
        </ToggleButtonGroup>
      )}
      <Stack direction="row" sx={{ alignItems: "center", gap: 0.5 }}>
        <IconButton
          aria-label={t("period.earlier")}
          onClick={() => onChange(view, movePeriod(view, date, -1))}
        >
          <ChevronLeft />
        </IconButton>
        <Button onClick={() => onChange(view, todayIn(zone))}>{t("period.today")}</Button>
        <IconButton
          aria-label={t("period.later")}
          onClick={() => onChange(view, movePeriod(view, date, 1))}
        >
          <ChevronRight />
        </IconButton>
      </Stack>
    </Stack>
  );
}
