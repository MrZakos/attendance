import DownloadOutlined from "@mui/icons-material/DownloadOutlined";
import UploadFileOutlined from "@mui/icons-material/UploadFileOutlined";
import Alert from "@mui/material/Alert";
import Box from "@mui/material/Box";
import Button from "@mui/material/Button";
import Card from "@mui/material/Card";
import CardContent from "@mui/material/CardContent";
import Chip from "@mui/material/Chip";
import Container from "@mui/material/Container";
import Paper from "@mui/material/Paper";
import Stack from "@mui/material/Stack";
import type { Theme } from "@mui/material/styles";
import Table from "@mui/material/Table";
import TableBody from "@mui/material/TableBody";
import TableCell from "@mui/material/TableCell";
import TableContainer from "@mui/material/TableContainer";
import TableHead from "@mui/material/TableHead";
import TableRow from "@mui/material/TableRow";
import Typography from "@mui/material/Typography";
import useMediaQuery from "@mui/material/useMediaQuery";
import { useQueryClient } from "@tanstack/react-query";
import { useCallback, useEffect, useRef, useState, type RefCallback } from "react";
import { useTranslation } from "react-i18next";
import { failureFromError, failureOf, readProblem, type Failure } from "../api/problems";
import type { components } from "../api/schema";
import { saveFile } from "../app/saveFile";
import { useServices } from "../app/services";
import { useCopy } from "../app/useCopy";
import { ProblemAlert } from "../auth/ProblemAlert";
import { displayTimeZone, platformTimeZone, useSession } from "../auth/session";
import { formatDateTime } from "../format/dateTime";
import { AdminTabs } from "./AdminTabs";
import { employeesQueryKey } from "./employees";
import {
  importTemplate,
  readImportFile,
  rejectionOf,
  type ImportFile,
  type ImportRejection,
  type LineProblems,
} from "./employeeImport";

type ImportedRow = components["schemas"]["EmployeeImportRowResponse"];

type LocalProblem = "tooLarge" | "unreadable" | "notUtf8";

type Outcome =
  | { kind: "local"; problem: LocalProblem }
  | { kind: "failure"; failure: Failure; unanswered: boolean }
  | { kind: "rejected"; rejection: ImportRejection }
  | { kind: "imported"; rows: readonly ImportedRow[] };

const fieldNames = ["personnelNumber", "displayName", "localName", "team"] as const;

const csvCodes = [
  "unterminated-quote",
  "empty",
  "header",
  "too-many-rows",
  "columns",
  "required",
  "too-long",
  "invalid",
  "duplicate",
  "taken",
  "unknown",
] as const;

const rowProblems = [
  "personnel-number-taken",
  "sign-in-name-taken",
  "team-missing",
  "company-suspended",
  "company-missing",
  "invalid-personnelNumber",
  "invalid-displayName",
  "invalid-localName",
] as const;

const localProblems: Record<Exclude<ImportFile["kind"], "read">, LocalProblem> = {
  "too-large": "tooLarge",
  unreadable: "unreadable",
  "not-utf8": "notUtf8",
};

function isOneOf<T extends string>(values: readonly T[], value: string): value is T {
  return (values as readonly string[]).includes(value);
}

export function ImportPage() {
  const { t, i18n } = useTranslation("admin");
  const { api } = useServices();
  const queryClient = useQueryClient();
  const input = useRef<HTMLInputElement>(null);
  const outcomeStart = useRef<HTMLElement | null>(null);
  const [file, setFile] = useState<File>();
  const [busy, setBusy] = useState(false);
  const [outcome, setOutcome] = useState<Outcome>();

  const startOfOutcome = useCallback((element: HTMLElement | null) => {
    outcomeStart.current = element;
  }, []);

  useEffect(() => {
    if (outcome !== undefined) {
      outcomeStart.current?.focus();
    }
  }, [outcome]);

  const failed = (failure: Failure, unanswered: boolean) => {
    setOutcome({ kind: "failure", failure, unanswered });
    if (unanswered) {
      void queryClient.invalidateQueries({ queryKey: employeesQueryKey });
    }
  };

  const upload = async () => {
    if (busy || file === undefined) {
      return;
    }

    setBusy(true);
    setOutcome(undefined);
    try {
      const read = await readImportFile(file);
      if (read.kind !== "read") {
        setOutcome({ kind: "local", problem: localProblems[read.kind] });
        return;
      }

      const { data, error, response } = await api.POST("/api/v1/employees/import", {
        body: read.text,
        bodySerializer: (body: string) => body,
        headers: { "Content-Type": "text/csv" },
      });
      if (data !== undefined) {
        setOutcome({ kind: "imported", rows: data.rows });
        setFile(undefined);
        void queryClient.invalidateQueries({ queryKey: employeesQueryKey });
        return;
      }

      const code = readProblem(error)?.code;
      if (code === "import-rejected") {
        setOutcome({ kind: "rejected", rejection: rejectionOf(error) });
      } else if (code === "csv-not-utf8") {
        setOutcome({ kind: "local", problem: "notUtf8" });
      } else if (response.status === 413) {
        setOutcome({ kind: "local", problem: "tooLarge" });
      } else {
        failed(failureOf(response, error), response.status >= 500);
      }
    } catch (error) {
      failed(failureFromError(error), true);
    } finally {
      setBusy(false);
    }
  };

  return (
    <Container maxWidth="lg" sx={{ py: 3 }}>
      <Stack spacing={2.5}>
        <AdminTabs />
        <Typography variant="h4" component="h1">
          {t("import.title")}
        </Typography>
        <Card variant="outlined">
          <CardContent>
            <Stack spacing={2}>
              <Typography>{t("import.intro")}</Typography>
              <Box>
                <Button
                  startIcon={<DownloadOutlined />}
                  onClick={() => saveFile(importTemplate(i18n.language), "employees.csv")}
                >
                  {t("import.template")}
                </Button>
              </Box>
              <input
                ref={input}
                type="file"
                accept=".csv,text/csv"
                hidden
                onChange={(event) => {
                  setFile(event.target.files?.[0]);
                  setOutcome(undefined);
                  event.target.value = "";
                }}
              />
              <Stack
                direction={{ xs: "column", sm: "row" }}
                useFlexGap
                sx={{ gap: 1.5, alignItems: { xs: "stretch", sm: "center" } }}
              >
                <Button
                  variant="outlined"
                  startIcon={<UploadFileOutlined />}
                  disabled={busy}
                  onClick={() => input.current?.click()}
                >
                  {t("import.choose")}
                </Button>
                <Button
                  variant="contained"
                  disabled={file === undefined}
                  aria-disabled={busy}
                  sx={busy ? { opacity: 0.65 } : undefined}
                  onClick={() => void upload()}
                >
                  {busy ? t("import.uploading") : t("import.upload")}
                </Button>
              </Stack>
              {file !== undefined && (
                <Typography color="text.secondary" sx={{ overflowWrap: "anywhere" }}>
                  {t("import.chosen", { name: file.name })}
                </Typography>
              )}
            </Stack>
          </CardContent>
        </Card>
        {outcome?.kind === "local" && (
          <Alert ref={startOfOutcome} tabIndex={-1} severity="error">
            {t(`import.${outcome.problem}`)}
          </Alert>
        )}
        {outcome?.kind === "failure" && (
          <Stack ref={startOfOutcome} tabIndex={-1} spacing={1.5}>
            <ProblemAlert failure={outcome.failure} />
            {outcome.unanswered && <Alert severity="warning">{t("import.maybeImported")}</Alert>}
          </Stack>
        )}
        {outcome?.kind === "rejected" && (
          <Rejection rejection={outcome.rejection} focusRef={startOfOutcome} />
        )}
        {outcome?.kind === "imported" && <Results rows={outcome.rows} focusRef={startOfOutcome} />}
      </Stack>
    </Container>
  );
}

function useLineText() {
  const { t } = useTranslation("admin");
  return (entry: LineProblems) => {
    const where =
      entry.line === undefined ? t("import.file") : t("import.line", { line: entry.line });
    const parts = entry.problems.map(({ field, codes }) => {
      const said = codes
        .map((code) => (isOneOf(csvCodes, code) ? t(`import.codes.${code}`) : code))
        .join(", ");
      if (field === "file" || field === "row") {
        return said;
      }

      const label = isOneOf(fieldNames, field) ? t(`import.fields.${field}`) : field;
      return `${label} ${said}`;
    });
    return `${where}: ${parts.join("; ")}`;
  };
}

function Rejection({
  rejection,
  focusRef,
}: {
  rejection: ImportRejection;
  focusRef: RefCallback<HTMLElement>;
}) {
  const { t } = useTranslation("admin");
  const lineText = useLineText();

  return (
    <Stack spacing={1.5}>
      <Alert severity="error">
        <Typography ref={focusRef} tabIndex={-1}>
          {t("import.rejected")}
        </Typography>
        <Box component="ul" sx={{ m: 0, mt: 1, pl: 2.5 }}>
          {rejection.lines.map((entry) => (
            <li key={entry.line ?? 0}>{lineText(entry)}</li>
          ))}
        </Box>
      </Alert>
      {rejection.unknownTeams.length > 0 && (
        <Alert severity="warning">
          {t("import.unknownTeams", { teams: rejection.unknownTeams.join(", ") })}
        </Alert>
      )}
    </Stack>
  );
}

function Results({
  rows,
  focusRef,
}: {
  rows: readonly ImportedRow[];
  focusRef: RefCallback<HTMLElement>;
}) {
  const { t, i18n } = useTranslation("admin");
  const { data: session } = useSession();
  const { copied, copy } = useCopy();
  const wide = useMediaQuery((theme: Theme) => theme.breakpoints.up("md"), { noSsr: true });
  const zone = session === undefined ? platformTimeZone : displayTimeZone(session);
  const added = rows.filter((row) => row.result === "Added");
  const count = (result: ImportedRow["result"]) =>
    rows.filter((row) => row.result === result).length;
  const expiries = added
    .map((row) => row.activationCodeExpiresAt)
    .filter((expires) => expires !== null)
    .toSorted();
  const firstExpiry = expiries[0];

  const detail = (row: ImportedRow) =>
    row.result === "Added"
      ? (row.activationCode ?? "")
      : row.problem === null
        ? ""
        : isOneOf(rowProblems, row.problem)
          ? t(`import.problems.${row.problem}`)
          : row.problem;

  const codeStyle = (row: ImportedRow) =>
    row.result === "Added"
      ? {
          fontFamily: "ui-monospace, SFMono-Regular, Consolas, monospace",
          overflowWrap: "anywhere",
        }
      : undefined;

  return (
    <Stack spacing={2} data-print>
      <Typography ref={focusRef} tabIndex={-1} variant="h5" component="h2">
        {t("import.results")}
      </Typography>
      <Typography>
        {t("import.summary", {
          added: added.length,
          unchanged: count("Unchanged"),
          failed: count("Failed"),
        })}
      </Typography>
      {firstExpiry !== undefined && (
        <Alert severity="warning">
          {t("import.codesOnce", {
            expires: formatDateTime(firstExpiry, zone, i18n.language),
            zone,
          })}
        </Alert>
      )}
      {added.length > 0 && (
        <Stack direction="row" useFlexGap sx={{ gap: 1, flexWrap: "wrap" }}>
          <Button
            variant="outlined"
            onClick={() =>
              void copy(
                added.map((row) => `${row.signInName}\t${row.activationCode ?? ""}`).join("\n"),
              )
            }
          >
            {copied ? t("import.copied") : t("import.copy")}
          </Button>
          <Button variant="outlined" onClick={() => window.print()}>
            {t("import.print")}
          </Button>
        </Stack>
      )}
      {wide ? (
        <TableContainer component={Paper} variant="outlined">
          <Table aria-label={t("import.results")}>
            <TableHead>
              <TableRow>
                <TableCell>{t("import.columns.line")}</TableCell>
                <TableCell>{t("import.columns.personnelNumber")}</TableCell>
                <TableCell>{t("import.columns.signInName")}</TableCell>
                <TableCell>{t("import.columns.result")}</TableCell>
                <TableCell>{t("import.columns.code")}</TableCell>
              </TableRow>
            </TableHead>
            <TableBody>
              {rows.map((row) => (
                <TableRow key={row.line}>
                  <TableCell>{row.line}</TableCell>
                  <TableCell>{row.personnelNumber}</TableCell>
                  <TableCell sx={{ overflowWrap: "anywhere" }}>{row.signInName}</TableCell>
                  <TableCell>
                    <ResultChip result={row.result} />
                  </TableCell>
                  <TableCell sx={codeStyle(row)}>{detail(row)}</TableCell>
                </TableRow>
              ))}
            </TableBody>
          </Table>
        </TableContainer>
      ) : (
        <Stack spacing={1.5}>
          {rows.map((row) => (
            <Card key={row.line} variant="outlined">
              <CardContent>
                <Stack spacing={0.75}>
                  <Typography variant="h6" component="h3" sx={{ overflowWrap: "anywhere" }}>
                    {row.signInName}
                  </Typography>
                  <Typography color="text.secondary">
                    {`${t("import.line", { line: row.line })} · ${row.personnelNumber}`}
                  </Typography>
                  <Box>
                    <ResultChip result={row.result} />
                  </Box>
                  {detail(row) !== "" && (
                    <Typography sx={codeStyle(row)}>
                      {row.result === "Added"
                        ? `${t("import.columns.code")}: ${detail(row)}`
                        : detail(row)}
                    </Typography>
                  )}
                </Stack>
              </CardContent>
            </Card>
          ))}
        </Stack>
      )}
    </Stack>
  );
}

function ResultChip({ result }: { result: ImportedRow["result"] }) {
  const { t } = useTranslation("admin");
  return (
    <Chip
      size="small"
      variant="outlined"
      color={result === "Added" ? "success" : result === "Failed" ? "error" : "default"}
      label={t(`import.result.${result}`)}
    />
  );
}
