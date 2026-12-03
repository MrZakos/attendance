import { dateTimeFormat } from "./formatters";

export function shownTimeZone(timeZone: string, fallback: string): string {
  try {
    return dateTimeFormat("en", { timeZone }).resolvedOptions().timeZone;
  } catch {
    return fallback;
  }
}

const hour = 3_600_000;

function wallFormat(timeZone: string): Intl.DateTimeFormat {
  return dateTimeFormat("en", {
    timeZone,
    year: "numeric",
    month: "2-digit",
    day: "2-digit",
    hour: "2-digit",
    minute: "2-digit",
    hourCycle: "h23",
  });
}

function wallClock(moment: number, timeZone: string): string {
  return wallFormat(timeZone).format(new Date(moment));
}

export function wallTime(instant: string, timeZone: string): string {
  const parts = wallFormat(timeZone).formatToParts(new Date(instant));
  const part = (type: Intl.DateTimeFormatPartTypes) =>
    parts.find((found) => found.type === type)?.value ?? "";
  return `${part("year")}-${part("month")}-${part("day")}T${part("hour")}:${part("minute")}`;
}

export function formatWallTime(wall: string, language: string): string {
  return dateTimeFormat(language, { timeStyle: "short", timeZone: "UTC" }).format(
    new Date(`${wall}:00Z`),
  );
}

function inRepeatedHour(instant: string, timeZone: string): boolean {
  const moment = Date.parse(instant);
  const wall = wallClock(moment, timeZone);
  return wall === wallClock(moment - hour, timeZone) || wall === wallClock(moment + hour, timeZone);
}

function withOffset(text: string, instant: string, timeZone: string, language: string): string {
  if (!inRepeatedHour(instant, timeZone)) {
    return text;
  }

  const offset = dateTimeFormat(language, { timeZone, timeZoneName: "shortOffset" })
    .formatToParts(new Date(instant))
    .find((part) => part.type === "timeZoneName")?.value;
  return offset === undefined ? text : `${text} ${offset}`;
}

export function formatDateTime(instant: string, timeZone: string, language: string): string {
  const text = dateTimeFormat(language, {
    dateStyle: "medium",
    timeStyle: "short",
    timeZone,
  }).format(new Date(instant));
  return withOffset(text, instant, timeZone, language);
}

export function formatDate(instant: string, timeZone: string, language: string): string {
  return dateTimeFormat(language, { dateStyle: "medium", timeZone }).format(new Date(instant));
}

export function formatTime(instant: string, timeZone: string, language: string): string {
  const text = dateTimeFormat(language, { timeStyle: "short", timeZone }).format(new Date(instant));
  return withOffset(text, instant, timeZone, language);
}

export function hoursAndMinutes(seconds: number): { hours: string; minutes: string } {
  const whole = Math.max(0, Math.trunc(seconds));
  return {
    hours: String(Math.trunc(whole / 3600)),
    minutes: String(Math.trunc((whole % 3600) / 60)).padStart(2, "0"),
  };
}

export function formatElapsed(milliseconds: number): string {
  const whole = Math.max(0, Math.trunc(milliseconds / 1000));
  const { hours, minutes } = hoursAndMinutes(whole);
  return `${hours}:${minutes}:${String(whole % 60).padStart(2, "0")}`;
}
