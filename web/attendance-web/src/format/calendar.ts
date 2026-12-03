import { dateTimeFormat } from "./formatters";

export type PeriodView = "day" | "week" | "month";

export type Period = { from: string; to: string };

export const periodViews: readonly PeriodView[] = ["day", "week", "month"];

const calendarDate = /^2\d{3}-\d{2}-\d{2}$/;

function moment(date: string): Date {
  return new Date(`${date}T00:00:00Z`);
}

function dateOf(value: Date): string {
  return value.toISOString().slice(0, 10);
}

export function isCalendarDate(value: string | null): value is string {
  if (value === null || !calendarDate.test(value)) {
    return false;
  }

  const parsed = moment(value);
  return !Number.isNaN(parsed.getTime()) && dateOf(parsed) === value;
}

export function isPeriodView(value: string | null): value is PeriodView {
  return value !== null && (periodViews as readonly string[]).includes(value);
}

export function todayIn(timeZone: string, now: Date = new Date()): string {
  const parts = dateTimeFormat("en", {
    timeZone,
    year: "numeric",
    month: "2-digit",
    day: "2-digit",
  }).formatToParts(now);
  const part = (type: Intl.DateTimeFormatPartTypes) =>
    parts.find((candidate) => candidate.type === type)?.value ?? "";
  return `${part("year")}-${part("month")}-${part("day")}`;
}

export function addDays(date: string, days: number): string {
  const next = moment(date);
  next.setUTCDate(next.getUTCDate() + days);
  return dateOf(next);
}

function firstOfMonth(date: string, monthsAhead: number): string {
  const start = moment(date);
  return dateOf(new Date(Date.UTC(start.getUTCFullYear(), start.getUTCMonth() + monthsAhead, 1)));
}

export function periodOf(view: PeriodView, date: string): Period {
  if (view === "day") {
    return { from: date, to: date };
  }

  if (view === "week") {
    const from = addDays(date, -((moment(date).getUTCDay() + 6) % 7));
    return { from, to: addDays(from, 6) };
  }

  const from = firstOfMonth(date, 0);
  return { from, to: addDays(firstOfMonth(date, 1), -1) };
}

export function movePeriod(view: PeriodView, date: string, step: 1 | -1): string {
  if (view === "day") {
    return addDays(date, step);
  }

  return view === "week" ? addDays(date, 7 * step) : firstOfMonth(date, step);
}

export function daysOf(period: Period): string[] {
  const days: string[] = [];
  for (let day = period.from; day <= period.to; day = addDays(day, 1)) {
    days.push(day);
  }

  return days;
}

export function weeksOf(period: Period): (string | null)[][] {
  const shown = daysOf({
    from: periodOf("week", period.from).from,
    to: periodOf("week", period.to).to,
  });
  const weeks: (string | null)[][] = [];
  for (let start = 0; start < shown.length; start += 7) {
    weeks.push(
      shown
        .slice(start, start + 7)
        .map((day) => (day < period.from || day > period.to ? null : day)),
    );
  }

  return weeks;
}

export function formatCalendarRange(period: Period, language: string): string {
  return dateTimeFormat(language, { dateStyle: "medium", timeZone: "UTC" }).formatRange(
    moment(period.from),
    moment(period.to),
  );
}

export function formatPeriod(view: PeriodView, period: Period, language: string): string {
  if (view === "day") {
    return formatCalendarDate(period.from, language, { dateStyle: "full" });
  }

  if (view === "month") {
    return formatCalendarDate(period.from, language, { month: "long", year: "numeric" });
  }

  return formatCalendarRange(period, language);
}

export function formatCalendarDate(
  date: string,
  language: string,
  options: Intl.DateTimeFormatOptions,
): string {
  return dateTimeFormat(language, { ...options, timeZone: "UTC" }).format(moment(date));
}
