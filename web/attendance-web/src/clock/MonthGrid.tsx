import Box from "@mui/material/Box";
import ButtonBase from "@mui/material/ButtonBase";
import Table from "@mui/material/Table";
import TableBody from "@mui/material/TableBody";
import TableCell from "@mui/material/TableCell";
import TableHead from "@mui/material/TableHead";
import TableRow from "@mui/material/TableRow";
import { useRef, useState, type FocusEvent, type KeyboardEvent } from "react";
import { useTranslation } from "react-i18next";
import { touchTarget } from "../app/theme";
import { addDays, formatCalendarDate, periodOf, weeksOf, type Period } from "../format/calendar";
import { listFormat } from "../format/formatters";
import type { TimesheetDay } from "./clocking";
import { statusMarks, useDuration } from "./ShiftParts";

const steps: Readonly<Record<string, number>> = {
  ArrowLeft: -1,
  ArrowRight: 1,
  ArrowUp: -7,
  ArrowDown: 7,
};

function targetOf(key: string, date: string): string | undefined {
  const step = steps[key];
  if (step !== undefined) {
    return addDays(date, step);
  }

  if (key === "Home") {
    return periodOf("week", date).from;
  }

  return key === "End" ? periodOf("week", date).to : undefined;
}

export function MonthGrid({
  period,
  chosen,
  today,
  days,
  labelledBy,
  onChoose,
}: {
  period: Period;
  chosen: string;
  today: string;
  days: readonly TimesheetDay[];
  labelledBy: string;
  onChoose: (date: string) => void;
}) {
  const { i18n } = useTranslation("clock");
  const table = useRef<HTMLTableElement>(null);
  const [focused, setFocused] = useState<string>();
  const byDate = new Map(days.map((day) => [day.date, day]));
  const weeks = weeksOf(period);
  const firstMonday = periodOf("week", period.from).from;
  const weekdays = [0, 1, 2, 3, 4, 5, 6].map((offset) => addDays(firstMonday, offset));
  const tabStop =
    focused !== undefined && focused >= period.from && focused <= period.to ? focused : chosen;

  const move = (event: KeyboardEvent, date: string) => {
    if (event.altKey || event.ctrlKey || event.metaKey) {
      return;
    }

    const target = targetOf(event.key, date);
    if (target === undefined) {
      return;
    }

    event.preventDefault();
    const next = target < period.from ? period.from : target > period.to ? period.to : target;
    setFocused(next);
    table.current?.querySelector<HTMLElement>(`[data-date="${next}"]`)?.focus();
  };

  const leave = (event: FocusEvent<HTMLTableElement>) => {
    const next = event.relatedTarget;
    if (!(next instanceof Node && event.currentTarget.contains(next))) {
      setFocused(undefined);
    }
  };

  return (
    <Table
      ref={table}
      aria-labelledby={labelledBy}
      padding="none"
      onBlur={leave}
      sx={{ tableLayout: "fixed", "& td, & th": { border: 0 } }}
    >
      <TableHead>
        <TableRow>
          {weekdays.map((weekday) => (
            <TableCell
              key={weekday}
              abbr={formatCalendarDate(weekday, i18n.language, { weekday: "long" })}
              align="center"
              sx={{ pb: 0.5, color: "text.secondary", typography: "caption", fontWeight: 600 }}
            >
              {formatCalendarDate(weekday, i18n.language, { weekday: "short" })}
            </TableCell>
          ))}
        </TableRow>
      </TableHead>
      <TableBody>
        {weeks.map((week, row) => (
          <TableRow key={week.find((date) => date !== null) ?? row}>
            {week.map((date, column) => (
              <TableCell key={date ?? `empty-${column}`} sx={{ p: 0.25 }}>
                {date !== null && (
                  <DayButton
                    date={date}
                    day={byDate.get(date)}
                    chosen={date === chosen}
                    today={date === today}
                    tabStop={date === tabStop}
                    onChoose={onChoose}
                    onFocus={setFocused}
                    onMove={move}
                  />
                )}
              </TableCell>
            ))}
          </TableRow>
        ))}
      </TableBody>
    </Table>
  );
}

function DayButton({
  date,
  day,
  chosen,
  today,
  tabStop,
  onChoose,
  onFocus,
  onMove,
}: {
  date: string;
  day: TimesheetDay | undefined;
  chosen: boolean;
  today: boolean;
  tabStop: boolean;
  onChoose: (date: string) => void;
  onFocus: (date: string) => void;
  onMove: (event: KeyboardEvent, date: string) => void;
}) {
  const { t, i18n } = useTranslation("clock");
  const duration = useDuration();
  const shifts = day?.shifts ?? [];
  const total = day?.totalSeconds ?? 0;
  const marks = statusMarks.filter((mark) => shifts.some((shift) => shift.status === mark.status));
  const label = listFormat(i18n.language, { type: "unit", style: "short" }).format([
    formatCalendarDate(date, i18n.language, { weekday: "long", day: "numeric", month: "long" }),
    ...(total > 0 ? [duration(total)] : []),
    ...marks.map((mark) => t(mark.text)),
  ]);

  return (
    <ButtonBase
      data-date={date}
      tabIndex={tabStop ? 0 : -1}
      aria-label={label}
      aria-pressed={chosen}
      aria-current={today ? "date" : undefined}
      onClick={() => onChoose(date)}
      onFocus={() => onFocus(date)}
      onKeyDown={(event) => onMove(event, date)}
      sx={{
        width: "100%",
        minHeight: { xs: touchTarget, sm: 64 },
        display: "flex",
        flexDirection: "column",
        justifyContent: "flex-start",
        gap: 0.25,
        py: 0.5,
        borderRadius: 1,
        border: 1,
        borderColor: "divider",
        ...(today && { outline: 2, outlineColor: "primary.main", outlineOffset: -2 }),
        ...(chosen
          ? { bgcolor: "primary.main", color: "primary.contrastText", borderColor: "primary.main" }
          : { "&:hover": { bgcolor: "action.hover" } }),
        ...(today && chosen && { outlineColor: "primary.contrastText", outlineOffset: -4 }),
        "&.Mui-focusVisible": {
          outline: 3,
          outlineColor: "primary.dark",
          outlineOffset: 1,
        },
      }}
    >
      <Box component="span" aria-hidden sx={{ typography: "body2", fontWeight: 600 }}>
        {formatCalendarDate(date, i18n.language, { day: "numeric" })}
      </Box>
      {total > 0 && (
        <Box
          component="span"
          aria-hidden
          sx={{
            typography: "caption",
            fontSize: { xs: "0.6875rem", sm: "0.75rem" },
            fontVariantNumeric: "tabular-nums",
            whiteSpace: "nowrap",
            maxWidth: "100%",
            overflow: "hidden",
          }}
        >
          {duration(total)}
        </Box>
      )}
      {marks.length > 0 && (
        <Box component="span" aria-hidden sx={{ display: "flex", gap: 0.25 }}>
          {marks.map(({ status, Icon, color }) => (
            <Icon
              key={status}
              color={chosen ? "inherit" : (color ?? "action")}
              sx={{ fontSize: 16 }}
            />
          ))}
        </Box>
      )}
    </ButtonBase>
  );
}
