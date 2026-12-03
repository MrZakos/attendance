import { z } from "../app/validation";

export const largestImport = 1024 * 1024;

const columns = ["personnelNumber", "displayName", "localName", "team"] as const;

export function importTemplate(language: string): Blob {
  const separator = language === "de-CH" ? ";" : ",";
  return new Blob([`\uFEFF${columns.join(separator)}\r\n`], { type: "text/csv;charset=utf-8" });
}

export type ImportFile =
  | { kind: "read"; text: string }
  | { kind: "too-large" }
  | { kind: "unreadable" }
  | { kind: "not-utf8" };

export async function readImportFile(file: Blob): Promise<ImportFile> {
  if (file.size > largestImport) {
    return { kind: "too-large" };
  }

  const bytes = await file.arrayBuffer().catch(() => undefined);
  if (bytes === undefined) {
    return { kind: "unreadable" };
  }

  try {
    return { kind: "read", text: new TextDecoder("utf-8", { fatal: true }).decode(bytes) };
  } catch {
    return { kind: "not-utf8" };
  }
}

export type LineProblems = {
  line: number | undefined;
  problems: readonly { field: string; codes: readonly string[] }[];
};

export type ImportRejection = {
  lines: readonly LineProblems[];
  unknownTeams: readonly string[];
};

const rejectionSchema = z.object({
  errors: z.record(z.string(), z.array(z.string())).optional(),
  unknownTeams: z.array(z.string()).optional(),
});

const lineKey = /^line (\d+): (.+)$/;

export function rejectionOf(body: unknown): ImportRejection {
  const parsed = rejectionSchema.safeParse(body);
  const errors = parsed.success ? (parsed.data.errors ?? {}) : {};
  const byLine = new Map<number | undefined, { field: string; codes: string[] }[]>();
  for (const [key, codes] of Object.entries(errors)) {
    const match = lineKey.exec(key);
    const line = match?.[1] === undefined ? undefined : Number.parseInt(match[1], 10);
    const field = match?.[2] ?? key;
    byLine.set(line, [...(byLine.get(line) ?? []), { field, codes }]);
  }

  return {
    lines: [...byLine.entries()]
      .map(([line, problems]) => ({ line, problems }))
      .toSorted((left, right) => (left.line ?? 0) - (right.line ?? 0)),
    unknownTeams: parsed.success ? (parsed.data.unknownTeams ?? []) : [],
  };
}
