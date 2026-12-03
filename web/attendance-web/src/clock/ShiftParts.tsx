import Block from "@mui/icons-material/Block";
import EditOutlined from "@mui/icons-material/EditOutlined";
import ErrorOutline from "@mui/icons-material/ErrorOutlineOutlined";
import PlayCircleOutline from "@mui/icons-material/PlayCircleOutlined";
import PostAddOutlined from "@mui/icons-material/PostAddOutlined";
import Chip from "@mui/material/Chip";
import Stack from "@mui/material/Stack";
import { useTranslation } from "react-i18next";
import { formatTime, hoursAndMinutes } from "../format/dateTime";
import type { Shift } from "./clocking";

export function useShiftTimes(zone: string): (shift: Shift) => string {
  const { t, i18n } = useTranslation("clock");
  return (shift) => {
    const start = formatTime(shift.clockIn.utc, zone, i18n.language);
    if (shift.clockOut !== null) {
      return t("shift.times", {
        start,
        end: formatTime(shift.clockOut.utc, zone, i18n.language),
      });
    }

    return shift.status === "Open" ? t("shift.untilNow", { start }) : t("shift.noEnd", { start });
  };
}

export function useDuration(): (seconds: number) => string {
  const { t } = useTranslation("clock");
  return (seconds) => t("shift.duration", hoursAndMinutes(seconds));
}

export function ShiftChips({ shift }: { shift: Shift }) {
  const { t } = useTranslation("clock");
  return (
    <Stack direction="row" useFlexGap sx={{ gap: 0.75, flexWrap: "wrap" }}>
      {shift.status === "Open" && (
        <Chip
          size="small"
          variant="outlined"
          color="primary"
          icon={<PlayCircleOutline />}
          label={t("shift.open")}
        />
      )}
      {shift.status === "MissingClockOut" && (
        <Chip
          size="small"
          variant="outlined"
          color="warning"
          icon={<ErrorOutline />}
          label={t("shift.missingClockOut")}
        />
      )}
      {shift.status === "Voided" && (
        <Chip size="small" variant="outlined" icon={<Block />} label={t("shift.voided")} />
      )}
      {shift.manual && (
        <Chip
          size="small"
          variant="outlined"
          icon={<PostAddOutlined />}
          label={t("shift.manual")}
        />
      )}
      {shift.corrected && (
        <Chip
          size="small"
          variant="outlined"
          icon={<EditOutlined />}
          label={t("shift.corrected")}
        />
      )}
    </Stack>
  );
}
