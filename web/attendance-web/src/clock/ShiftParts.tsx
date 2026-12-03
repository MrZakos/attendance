import type { SvgIconComponent } from "@mui/icons-material";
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

export const statusMarks: readonly {
  status: Shift["status"];
  Icon: SvgIconComponent;
  color?: "primary" | "warning";
  text: "shift.open" | "shift.missingClockOut" | "shift.voided";
}[] = [
  { status: "Open", Icon: PlayCircleOutline, color: "primary", text: "shift.open" },
  {
    status: "MissingClockOut",
    Icon: ErrorOutline,
    color: "warning",
    text: "shift.missingClockOut",
  },
  { status: "Voided", Icon: Block, text: "shift.voided" },
];

export function ShiftChips({ shift }: { shift: Shift }) {
  const { t } = useTranslation("clock");
  return (
    <Stack direction="row" useFlexGap sx={{ gap: 0.75, flexWrap: "wrap" }}>
      {statusMarks
        .filter((mark) => mark.status === shift.status)
        .map(({ status, Icon, color, text }) => (
          <Chip
            key={status}
            size="small"
            variant="outlined"
            color={color}
            icon={<Icon />}
            label={t(text)}
          />
        ))}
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
