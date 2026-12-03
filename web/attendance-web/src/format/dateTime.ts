export function shownTimeZone(timeZone: string, fallback: string): string {
  try {
    return new Intl.DateTimeFormat("en", { timeZone }).resolvedOptions().timeZone;
  } catch {
    return fallback;
  }
}

export function formatDateTime(instant: string, timeZone: string, language: string): string {
  return new Intl.DateTimeFormat(language, {
    dateStyle: "medium",
    timeStyle: "short",
    timeZone,
  }).format(new Date(instant));
}

export function formatDate(instant: string, timeZone: string, language: string): string {
  return new Intl.DateTimeFormat(language, { dateStyle: "medium", timeZone }).format(
    new Date(instant),
  );
}

export function formatTime(instant: string, timeZone: string, language: string): string {
  return new Intl.DateTimeFormat(language, { timeStyle: "short", timeZone }).format(
    new Date(instant),
  );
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
