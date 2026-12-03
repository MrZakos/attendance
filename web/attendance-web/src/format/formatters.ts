const formats = new Map<string, Intl.DateTimeFormat>();

export function dateTimeFormat(
  language: string,
  options: Intl.DateTimeFormatOptions,
): Intl.DateTimeFormat {
  const key = JSON.stringify([language, options]);
  const known = formats.get(key);
  if (known !== undefined) {
    return known;
  }

  const created = new Intl.DateTimeFormat(language, options);
  formats.set(key, created);
  return created;
}
