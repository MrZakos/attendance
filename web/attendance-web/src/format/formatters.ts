const dateTimeFormats = new Map<string, Intl.DateTimeFormat>();
const listFormats = new Map<string, Intl.ListFormat>();

function cached<T>(store: Map<string, T>, key: string, create: () => T): T {
  const known = store.get(key);
  if (known !== undefined) {
    return known;
  }

  const created = create();
  store.set(key, created);
  return created;
}

export function dateTimeFormat(
  language: string,
  options: Intl.DateTimeFormatOptions,
): Intl.DateTimeFormat {
  return cached(
    dateTimeFormats,
    JSON.stringify([language, options]),
    () => new Intl.DateTimeFormat(language, options),
  );
}

export function listFormat(language: string, options: Intl.ListFormatOptions): Intl.ListFormat {
  return cached(
    listFormats,
    JSON.stringify([language, options]),
    () => new Intl.ListFormat(language, options),
  );
}
