import { fireEvent, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { saveFile } from "../app/saveFile";
import {
  adminSession,
  antiforgeryTokens,
  fakeServer,
  json,
  problem,
  type Handler,
} from "../test/fakeServer";
import { renderApp } from "../test/renderApp";
import { setWideScreen } from "../test/screenWidth";

vi.mock("../app/saveFile", async (importOriginal) => ({
  ...(await importOriginal<Record<string, unknown>>()),
  saveFile: vi.fn<(contents: Blob, name: string) => void>(),
}));

const csv = "personnelNumber,displayName,localName,team\r\nP-9,Mia Brunner,mia,Kitchen\r\n";

const imported = {
  rows: [
    {
      line: 2,
      personnelNumber: "P-9",
      signInName: "mia@demo",
      result: "Added",
      employeeId: "5e0c1b7d-0000-4000-8000-0000000000e9",
      activationCode: "K7QF-2M9X-RT4P",
      activationCodeExpiresAt: "2026-12-10T16:00:00Z",
      problem: null,
    },
    {
      line: 3,
      personnelNumber: "P-1",
      signInName: "anna@demo",
      result: "Unchanged",
      employeeId: null,
      activationCode: null,
      activationCodeExpiresAt: null,
      problem: null,
    },
    {
      line: 4,
      personnelNumber: "P-8",
      signInName: "noah@demo",
      result: "Failed",
      employeeId: null,
      activationCode: null,
      activationCodeExpiresAt: null,
      problem: "sign-in-name-taken",
    },
  ],
};

function importServer(answer: Handler) {
  return fakeServer({
    "GET /auth/antiforgery": antiforgeryTokens(),
    "GET /auth/session": () => json(200, adminSession),
    "POST /api/v1/employees/import": answer,
  });
}

function choose(file: File) {
  const input = document.querySelector<HTMLInputElement>('input[type="file"]');
  if (input === null) {
    throw new Error("The page has no file input.");
  }

  fireEvent.change(input, { target: { files: [file] } });
}

function csvFile(contents: BlobPart, name = "staff.csv") {
  return new File([contents], name, { type: "text/csv" });
}

describe("the employee import", () => {
  beforeEach(() => {
    vi.mocked(saveFile).mockClear();
  });

  it("offers a template with the columns, in UTF-8 with commas in English", async () => {
    const user = userEvent.setup();
    renderApp(
      "/admin/import",
      importServer(() => json(200, imported)),
    );

    await user.click(await screen.findByRole("button", { name: "Download the template" }));

    const [contents, name] = vi.mocked(saveFile).mock.calls[0] ?? [];
    expect(name).toBe("employees.csv");
    const bytes = new Uint8Array((await contents?.arrayBuffer()) ?? new ArrayBuffer(0));
    expect(bytes.slice(0, 3)).toEqual(new Uint8Array([0xef, 0xbb, 0xbf]));
    expect(new TextDecoder().decode(bytes)).toBe("personnelNumber,displayName,localName,team\r\n");
  });

  it("uses semicolons in the German template, as Swiss spreadsheets expect", async () => {
    const user = userEvent.setup();
    renderApp(
      "/admin/import",
      importServer(() => json(200, imported)),
      "de-CH",
    );

    await user.click(await screen.findByRole("button", { name: "Vorlage herunterladen" }));

    const [contents] = vi.mocked(saveFile).mock.calls[0] ?? [];
    expect(await contents?.text()).toBe("personnelNumber;displayName;localName;team\r\n");
  });

  it("sends the file as CSV and shows each row's result with the codes once", async () => {
    setWideScreen(true);
    const user = userEvent.setup();
    const sent: { type: string | null; body: string }[] = [];
    const server = importServer(async (request) => {
      sent.push({ type: request.headers.get("Content-Type"), body: await request.text() });
      return json(200, imported, { "Cache-Control": "no-store" });
    });
    const { services } = renderApp("/admin/import", server);

    await screen.findByRole("button", { name: "Choose a CSV file" });
    expect(screen.getByRole("button", { name: "Import" })).toBeDisabled();
    choose(csvFile(csv));
    expect(screen.getByText("Chosen: staff.csv")).toBeVisible();
    await user.click(screen.getByRole("button", { name: "Import" }));

    const table = await screen.findByRole("table", { name: "Result" });
    await waitFor(() => expect(screen.getByRole("heading", { name: "Result" })).toHaveFocus());
    expect(sent).toEqual([{ type: "text/csv", body: csv }]);
    expect(screen.getByText("1 added, 1 unchanged, 1 not added.")).toBeVisible();
    expect(
      screen.getByText(
        "The activation codes are shown only now and expire on Dec 10, 2026, 5:00 PM (Europe/Zurich). Copy or print them before you leave this page.",
      ),
    ).toBeVisible();
    const rows = within(table).getAllByRole("row");
    expect(rows[1]).toHaveTextContent("2P-9mia@demoAddedK7QF-2M9X-RT4P");
    expect(rows[2]).toHaveTextContent("3P-1anna@demoUnchanged");
    expect(rows[3]).toHaveTextContent(
      "4P-8noah@demoNot addedThe sign-in name was taken meanwhile.",
    );
    expect(
      JSON.stringify(
        services.queryClient
          .getQueryCache()
          .getAll()
          .map((query) => query.state.data),
      ),
    ).not.toContain("K7QF");
  });

  it("lists every rejected line and the teams that do not exist", async () => {
    const user = userEvent.setup();
    renderApp(
      "/admin/import",
      importServer(() =>
        json(400, {
          status: 400,
          code: "import-rejected",
          title: "Nothing was imported.",
          errors: {
            "line 4: personnelNumber": ["duplicate"],
            "line 2: localName": ["invalid"],
            "line 4: team": ["unknown"],
            "line 7: row": ["columns"],
          },
          unknownTeams: ["Bar", "Garden"],
        }),
      ),
    );

    await screen.findByRole("button", { name: "Choose a CSV file" });
    choose(csvFile(csv));
    await user.click(screen.getByRole("button", { name: "Import" }));

    const report = await screen.findByText(
      "Nothing was imported. Fix these lines and import the file again:",
    );
    await waitFor(() => expect(report).toHaveFocus());
    const items = within(
      report.closest<HTMLElement>(".MuiAlert-root") ?? document.body,
    ).getAllByRole("listitem");
    expect(items.map((item) => item.textContent)).toEqual([
      "Line 2: sign-in name not valid",
      "Line 4: personnel number used twice in the file; team does not exist",
      "Line 7: the number of columns does not match the first line",
    ]);
    expect(
      screen.getByText(
        "These teams do not exist yet: Bar, Garden. Create them first or remove them from the file.",
      ),
    ).toBeVisible();
  });

  it("explains a wrong first line in German", async () => {
    const user = userEvent.setup();
    renderApp(
      "/admin/import",
      importServer(() =>
        json(400, {
          status: 400,
          code: "import-rejected",
          errors: { "line 1: file": ["header"] },
          unknownTeams: [],
        }),
      ),
      "de-CH",
    );

    await screen.findByRole("button", { name: "CSV-Datei wählen" });
    choose(csvFile(csv));
    await user.click(screen.getByRole("button", { name: "Importieren" }));

    expect(
      await screen.findByText(
        "Zeile 1: die erste Zeile muss die Spalten personnelNumber, displayName, localName und bei Bedarf team nennen",
      ),
    ).toBeVisible();
  });

  it("refuses a file over 1 MB without sending it", async () => {
    const user = userEvent.setup();
    const server = importServer(() => json(200, imported));
    renderApp("/admin/import", server);

    await screen.findByRole("button", { name: "Choose a CSV file" });
    choose(csvFile("x".repeat(1024 * 1024 + 1)));
    await user.click(screen.getByRole("button", { name: "Import" }));

    expect(await screen.findByText("The file is larger than 1 MB.")).toBeVisible();
    expect(server.requests.some((request) => request.method === "POST")).toBe(false);
  });

  it("refuses a file that is not UTF-8 without sending it", async () => {
    const user = userEvent.setup();
    const server = importServer(() => json(200, imported));
    renderApp("/admin/import", server);

    await screen.findByRole("button", { name: "Choose a CSV file" });
    choose(csvFile(new Uint8Array([0x50, 0x2d, 0x31, 0x2c, 0x4d, 0xfc, 0x6c, 0x6c, 0x65, 0x72])));
    await user.click(screen.getByRole("button", { name: "Import" }));

    expect(
      await screen.findByText(
        'The file is not in UTF-8. Save it as "CSV UTF-8" and choose it again.',
      ),
    ).toBeVisible();
    expect(server.requests.some((request) => request.method === "POST")).toBe(false);
  });

  it("asks to choose the file again when it can no longer be read", async () => {
    const user = userEvent.setup();
    const server = importServer(() => json(200, imported));
    renderApp("/admin/import", server);
    const changed = csvFile(csv);
    Object.defineProperty(changed, "arrayBuffer", {
      value: () => Promise.reject(new DOMException("The file changed.", "NotReadableError")),
    });

    await screen.findByRole("button", { name: "Choose a CSV file" });
    choose(changed);
    await user.click(screen.getByRole("button", { name: "Import" }));

    expect(
      await screen.findByText(
        "The file could not be read. If you changed it after choosing it, choose it again.",
      ),
    ).toBeVisible();
    expect(server.requests.some((request) => request.method === "POST")).toBe(false);
  });

  it("keeps the codes on the page: the file is cleared after an import and cannot change meanwhile", async () => {
    const user = userEvent.setup();
    let answer: (() => void) | undefined;
    const answered = new Promise<void>((resolve) => {
      answer = resolve;
    });
    renderApp(
      "/admin/import",
      importServer(async () => {
        await answered;
        return json(200, imported);
      }),
    );

    await screen.findByRole("button", { name: "Choose a CSV file" });
    choose(csvFile(csv));
    expect(document.querySelector<HTMLInputElement>('input[type="file"]')?.value).toBe("");
    await user.click(screen.getByRole("button", { name: "Import" }));
    expect(await screen.findByRole("button", { name: "Importing…" })).toBeVisible();
    expect(screen.getByRole("button", { name: "Choose a CSV file" })).toBeDisabled();
    answer?.();

    expect(await screen.findByText("Activation code: K7QF-2M9X-RT4P")).toBeVisible();
    expect(screen.getByRole("button", { name: "Import" })).toBeDisabled();
    expect(screen.queryByText("Chosen: staff.csv")).not.toBeInTheDocument();
  });

  it("warns that people may have been added when the answer is lost", async () => {
    const user = userEvent.setup();
    renderApp(
      "/admin/import",
      importServer(() => {
        throw new TypeError("Failed to fetch");
      }),
    );

    await screen.findByRole("button", { name: "Choose a CSV file" });
    choose(csvFile(csv));
    await user.click(screen.getByRole("button", { name: "Import" }));

    expect(
      await screen.findByText(
        "Some people may have been added before the answer was lost. Importing the file again lists them as unchanged, without codes; resetting the password on their page gives them a code.",
      ),
    ).toBeVisible();
    expect(
      screen.getByText("The server cannot be reached. Check your connection and try again."),
    ).toBeVisible();
    expect(screen.getByRole("button", { name: "Import" })).toBeEnabled();
  });

  it("says so when the server finds the file too large", async () => {
    const user = userEvent.setup();
    renderApp(
      "/admin/import",
      importServer(() => problem(413, "request-too-large")),
    );

    await screen.findByRole("button", { name: "Choose a CSV file" });
    choose(csvFile(csv));
    await user.click(screen.getByRole("button", { name: "Import" }));

    expect(await screen.findByText("The file is larger than 1 MB.")).toBeVisible();
  });

  it("shows results as cards on phones", async () => {
    const user = userEvent.setup();
    renderApp(
      "/admin/import",
      importServer(() => json(200, imported)),
    );

    await screen.findByRole("button", { name: "Choose a CSV file" });
    choose(csvFile(csv));
    await user.click(screen.getByRole("button", { name: "Import" }));

    const card = (await screen.findByRole("heading", { name: "mia@demo" })).closest(
      ".MuiCard-root",
    );
    expect(card).toHaveTextContent("Line 2 · P-9");
    expect(card).toHaveTextContent("Activation code: K7QF-2M9X-RT4P");
    expect(screen.queryByRole("table")).not.toBeInTheDocument();
    await waitFor(() => expect(screen.getByRole("heading", { name: "Result" })).toBeVisible());
  });
});
