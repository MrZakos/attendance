import { act, fireEvent, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, describe, expect, it } from "vitest";
import {
  antiforgeryTokens,
  fakeServer,
  json,
  managerSession,
  problem,
  readBody,
  type Handler,
} from "../test/fakeServer";
import { cardOf } from "../test/cards";
import { renderApp } from "../test/renderApp";
import { setWideScreen } from "../test/screenWidth";
import {
  anna,
  ben,
  closedShift,
  former,
  kitchen,
  lea,
  listed,
  teamPeople,
  type TestShift,
} from "../test/team";
import { forgetEditKeys } from "./shiftEdits";

const [annaPerson, benPerson, leaPerson] = teamPeople.people;

const annaShift = closedShift(
  "0b9f4f9e-0000-4000-8000-000000000041",
  "2026-10-20",
  "2026-10-20T06:00:00Z",
  "2026-10-20T15:00:00Z",
);

const benShift = closedShift(
  "0b9f4f9e-0000-4000-8000-000000000042",
  "2026-10-21",
  "2026-10-21T06:30:00Z",
  "2026-10-21T14:30:00Z",
);

const leaShift: TestShift = {
  ...closedShift(
    "0b9f4f9e-0000-4000-8000-000000000043",
    "2026-10-22",
    "2026-10-22T07:00:00Z",
    "2026-10-22T07:00:00Z",
  ),
  status: "MissingClockOut",
  clockOut: null,
  durationSeconds: null,
};

const page = "/team/shifts?view=week&date=2026-10-21";

function shiftsServer(writes: Record<string, Handler> = {}) {
  const items = [
    listed(annaPerson ?? never(), annaShift),
    listed(benPerson ?? never(), benShift),
    listed(leaPerson ?? never(), leaShift),
  ];
  return fakeServer({
    "GET /auth/antiforgery": antiforgeryTokens(),
    "GET /auth/session": () => json(200, managerSession),
    "GET /api/v1/attendance/people": () => json(200, teamPeople),
    "GET /api/v1/attendance/shifts": (request) => {
      const query = new URL(request.url).searchParams;
      const team = query.get("teamId");
      const person = query.get("employeeId");
      const flag = query.get("flag");
      const chosen = items.filter(
        (item) =>
          (team === null || item.teamId === team) &&
          (person === null || item.employeeId === person) &&
          (flag === null ||
            (flag === "missing-clock-out" && item.shift.status === "MissingClockOut")),
      );
      const after = query.get("after");
      const pageItems = after === null ? chosen.slice(0, 2) : chosen.slice(2);
      return json(200, {
        items: pageItems,
        next: after === null && chosen.length > 2 ? "page-2" : null,
        timeZone: "Europe/Zurich",
      });
    },
    ...writes,
  });
}

function never(): never {
  throw new Error("A fixture is missing.");
}

function sentTo(server: ReturnType<typeof shiftsServer>, method: string, part: string) {
  return server.requests.filter(
    (request) => request.method === method && new URL(request.url).pathname.includes(part),
  );
}

function setTime(label: string, value: string) {
  fireEvent.change(screen.getByLabelText(new RegExp(`^${label}`)), { target: { value } });
}

async function openAddDialog() {
  await userEvent.click(await screen.findByRole("button", { name: "Add shift" }));
  const dialog = await screen.findByRole("dialog", { name: "Add a shift" });
  await userEvent.click(within(dialog).getByLabelText(/^Person/));
  await userEvent.click(await screen.findByRole("option", { name: "Anna Keller, P-1" }));
  setTime("Start", "2026-10-25T02:30");
  setTime("End", "2026-10-25T06:00");
  await userEvent.type(within(dialog).getByLabelText(/^Reason/), "Forgot to clock");
  return dialog;
}

const twice: Handler = () =>
  json(400, {
    status: 400,
    code: "offset-required",
    errors: { start: ["This local time happened twice; send it with its offset."] },
    offsets: ["+02:00", "+01:00"],
  });

describe("Team shifts", () => {
  afterEach(() => {
    forgetEditKeys();
  });

  it("list the period's shifts with their marks, as cards on a phone, and load more", async () => {
    renderApp(page, shiftsServer());

    expect(await screen.findByRole("heading", { name: "Team shifts", level: 1 })).toBeVisible();
    expect(await screen.findByRole("heading", { name: "Anna Keller" })).toBeVisible();
    expect(screen.getByText(/^Tue, Oct 20, 8:00\sAM – 5:00\sPM$/)).toBeVisible();
    expect(screen.queryByRole("heading", { name: "Lea Frei" })).not.toBeInTheDocument();

    await userEvent.click(screen.getByRole("button", { name: "Load more" }));

    expect(await screen.findByRole("heading", { name: "Lea Frei" })).toBeVisible();
    const card = cardOf(screen.getByRole("heading", { name: "Lea Frei" }));
    expect(within(card).getByText("Clock-out missing")).toBeVisible();
    expect(card).toHaveFocus();
    expect(screen.queryByRole("button", { name: "Load more" })).not.toBeInTheDocument();
  });

  it("focus the first loaded shift once, so a switch to the table leaves the focus alone", async () => {
    renderApp(page, shiftsServer());

    await userEvent.click(await screen.findByRole("button", { name: "Load more" }));
    expect(cardOf(await screen.findByRole("heading", { name: "Lea Frei" }))).toHaveFocus();
    act(() => {
      setWideScreen(true);
    });

    expect(await screen.findByRole("table", { name: "Team shifts" })).toBeVisible();
    expect(screen.getByText("Lea Frei").closest("tr")).not.toHaveFocus();
  });

  it("list them in a table on a wider screen", async () => {
    setWideScreen(true);
    renderApp(page, shiftsServer());

    const table = await screen.findByRole("table", { name: "Team shifts" });
    expect(await within(table).findByText("Anna Keller")).toBeVisible();
    expect(within(table).getByRole("columnheader", { name: "Marks" })).toBeVisible();
  });

  it("keep the filters in the address and send them", async () => {
    const server = shiftsServer();
    const { router } = renderApp(page, server);
    await screen.findByRole("heading", { name: "Anna Keller" });

    expect(screen.getByRole("option", { name: "Old Hand, P-4, no longer active" })).toBeVisible();
    await userEvent.selectOptions(screen.getByLabelText("Team"), kitchen);
    await userEvent.selectOptions(screen.getByLabelText("Person"), ben);
    await userEvent.selectOptions(screen.getByLabelText("Mark"), "corrected");

    await waitFor(() => {
      expect(new URLSearchParams(router.state.location.search).get("flag")).toBe("corrected");
    });
    const query = new URLSearchParams(router.state.location.search);
    expect(query.get("team")).toBe(kitchen);
    expect(query.get("person")).toBe(ben);
    const last = new URL(sentTo(server, "GET", "/attendance/shifts").at(-1)?.url ?? never());
    expect(last.searchParams.get("teamId")).toBe(kitchen);
    expect(last.searchParams.get("employeeId")).toBe(ben);
    expect(last.searchParams.get("flag")).toBe("corrected");
    expect(last.searchParams.get("from")).toBe("2026-10-19");
    expect(last.searchParams.get("to")).toBe("2026-10-25");
  });

  it("drop a person who is not in the newly chosen team", async () => {
    const { router } = renderApp(`${page}&person=${lea}`, shiftsServer());
    await screen.findByRole("heading", { name: "Lea Frei" });

    await userEvent.selectOptions(screen.getByLabelText("Team"), kitchen);

    await waitFor(() => {
      expect(new URLSearchParams(router.state.location.search).get("team")).toBe(kitchen);
    });
    expect(new URLSearchParams(router.state.location.search).get("person")).toBeNull();
  });

  it("gain a shift added with a reason, asking which time is meant in the repeated autumn hour", async () => {
    let posts = 0;
    const server = shiftsServer({
      "POST /api/v1/attendance/shifts": (request) => {
        posts += 1;
        return posts === 1 ? twice(request) : json(201, { ...annaShift, manual: true });
      },
    });
    renderApp(page, server);
    const dialog = await openAddDialog();

    await userEvent.click(within(dialog).getByRole("button", { name: "Save" }));

    const choice = await within(dialog).findByRole("radiogroup", {
      name: /^The clocks went back that night, so 2:30\sAM happened twice\. Which one do you mean\?$/,
    });
    await userEvent.click(within(choice).getByLabelText(/^The first 2:30\sAM \(UTC\+02:00\)$/));
    await userEvent.click(within(dialog).getByRole("button", { name: "Save" }));

    expect(await screen.findByText("Shift added.")).toBeVisible();
    expect(screen.queryByRole("dialog")).not.toBeInTheDocument();
    const [first, second] = sentTo(server, "POST", "/attendance/shifts");
    expect(await readBody(first ?? never())).toEqual({
      employeeId: anna,
      start: "2026-10-25T02:30",
      end: "2026-10-25T06:00",
      reason: "Forgot to clock",
    });
    expect((await readBody(second ?? never())).start).toBe("2026-10-25T02:30+02:00");
    expect(second?.headers.get("Idempotency-Key")).not.toBe(first?.headers.get("Idempotency-Key"));
  });

  it("ask for both times when the start and the end fall in the repeated hour", async () => {
    let posts = 0;
    const server = shiftsServer({
      "POST /api/v1/attendance/shifts": (request) => {
        posts += 1;
        if (posts === 1) {
          return twice(request);
        }

        return posts === 2
          ? json(400, {
              status: 400,
              code: "offset-required",
              errors: { end: ["This local time happened twice; send it with its offset."] },
              offsets: ["+02:00", "+01:00"],
            })
          : json(201, { ...annaShift, manual: true });
      },
    });
    renderApp(page, server);
    const dialog = await openAddDialog();
    setTime("Start", "2026-10-25T02:10");
    setTime("End", "2026-10-25T02:50");

    await userEvent.click(within(dialog).getByRole("button", { name: "Save" }));
    const startChoice = await within(dialog).findByRole("radiogroup", { name: /2:10\sAM/ });
    await userEvent.click(within(startChoice).getByLabelText(/^The first 2:10\sAM/));
    await userEvent.click(within(dialog).getByRole("button", { name: "Save" }));
    const endChoice = await within(dialog).findByRole("radiogroup", { name: /2:50\sAM/ });

    expect(startChoice).toBeInTheDocument();
    expect(within(startChoice).getByLabelText(/^The first 2:10\sAM/)).toBeChecked();
    await userEvent.click(within(endChoice).getByLabelText(/^The second 2:50\sAM/));
    await userEvent.click(within(dialog).getByRole("button", { name: "Save" }));

    expect(await screen.findByText("Shift added.")).toBeVisible();
    const third = sentTo(server, "POST", "/attendance/shifts")[2] ?? never();
    expect(await readBody(third)).toMatchObject({
      start: "2026-10-25T02:10+02:00",
      end: "2026-10-25T02:50+01:00",
    });
  });

  it("refuse a time skipped in spring on its field", async () => {
    renderApp(
      page,
      shiftsServer({
        "POST /api/v1/attendance/shifts": () =>
          json(400, {
            status: 400,
            code: "time-skipped",
            errors: { start: ["This local time does not exist."] },
          }),
      }),
    );
    const dialog = await openAddDialog();

    await userEvent.click(within(dialog).getByRole("button", { name: "Save" }));

    expect(
      await within(dialog).findByText(
        "This time does not exist on that day: the clocks moved forward.",
      ),
    ).toBeVisible();
    expect(within(dialog).getByLabelText(/^Start/)).toHaveFocus();
  });

  it("repeat a lost add with the same key, so it is never made twice", async () => {
    let posts = 0;
    const server = shiftsServer({
      "POST /api/v1/attendance/shifts": () => {
        posts += 1;
        if (posts === 1) {
          throw new TypeError("Failed to fetch");
        }

        return json(201, { ...annaShift, manual: true });
      },
    });
    renderApp(page, server);
    const dialog = await openAddDialog();
    setTime("Start", "2026-10-24T08:00");
    setTime("End", "2026-10-24T12:00");

    await userEvent.click(within(dialog).getByRole("button", { name: "Save" }));
    expect(await within(dialog).findByRole("alert")).toHaveTextContent(
      "It is not certain this was saved. Saving the same entries again is safe: they are recorded only once.",
    );
    await userEvent.click(within(dialog).getByRole("button", { name: "Save" }));

    expect(await screen.findByText("Shift added.")).toBeVisible();
    const [first, second] = sentTo(server, "POST", "/attendance/shifts");
    expect(second?.headers.get("Idempotency-Key")).toBe(first?.headers.get("Idempotency-Key"));
  });

  it("fetch the list again when a dialog closes, so a save of uncertain outcome shows up", async () => {
    const server = shiftsServer({
      "POST /api/v1/attendance/shifts": () => {
        throw new TypeError("Failed to fetch");
      },
    });
    renderApp(page, server);
    const dialog = await openAddDialog();

    await userEvent.click(within(dialog).getByRole("button", { name: "Save" }));
    expect(await within(dialog).findByRole("alert")).toHaveTextContent(
      "It is not certain this was saved.",
    );
    const fetched = sentTo(server, "GET", "/attendance/shifts").length;
    await userEvent.click(within(dialog).getByRole("button", { name: "Cancel" }));

    await waitFor(() => {
      expect(sentTo(server, "GET", "/attendance/shifts").length).toBeGreaterThan(fetched);
    });
  });

  it("fetch the list again when a save cancelled meanwhile ends uncertain", async () => {
    const losses: ((reason: unknown) => void)[] = [];
    const server = shiftsServer({
      "POST /api/v1/attendance/shifts": () =>
        new Promise<Response>((_resolve, reject) => {
          losses.push(reject);
        }),
    });
    renderApp(page, server);
    const dialog = await openAddDialog();
    setTime("Start", "2026-10-24T08:00");
    setTime("End", "2026-10-24T12:00");
    await userEvent.click(within(dialog).getByRole("button", { name: "Save" }));
    await waitFor(() => {
      expect(sentTo(server, "POST", "/attendance/shifts")).toHaveLength(1);
    });
    await userEvent.click(within(dialog).getByRole("button", { name: "Cancel" }));
    await waitFor(() => {
      expect(screen.queryByRole("dialog")).not.toBeInTheDocument();
    });
    const fetched = sentTo(server, "GET", "/attendance/shifts").length;

    losses[0]?.(new TypeError("Failed to fetch"));

    await waitFor(() => {
      expect(sentTo(server, "GET", "/attendance/shifts").length).toBeGreaterThan(fetched);
    });
  });

  it("keep the focus on Save while saving, and ignore a second press", async () => {
    const answers: ((response: Response) => void)[] = [];
    const server = shiftsServer({
      "POST /api/v1/attendance/shifts": () =>
        new Promise<Response>((resolve) => {
          answers.push(resolve);
        }),
    });
    renderApp(page, server);
    const dialog = await openAddDialog();
    setTime("Start", "2026-10-24T08:00");
    setTime("End", "2026-10-24T12:00");

    await userEvent.click(within(dialog).getByRole("button", { name: "Save" }));
    const saving = await within(dialog).findByRole("button", { name: "Saving…" });
    expect(saving).toHaveAttribute("aria-disabled", "true");
    expect(saving).toHaveFocus();
    await waitFor(() => {
      expect(sentTo(server, "POST", "/attendance/shifts")).toHaveLength(1);
    });
    await userEvent.click(saving);
    answers[0]?.(json(201, { ...annaShift, manual: true }));

    expect(await screen.findByText("Shift added.")).toBeVisible();
    expect(sentTo(server, "POST", "/attendance/shifts")).toHaveLength(1);
  });

  it("start an added shift with no one chosen when the filter shows a former employee", async () => {
    const server = shiftsServer();
    renderApp(`${page}&person=${former}`, server);

    await userEvent.click(await screen.findByRole("button", { name: "Add shift" }));
    const dialog = await screen.findByRole("dialog", { name: "Add a shift" });
    const person = within(dialog).getByLabelText(/^Person/);
    expect(person).toHaveValue("");
    await userEvent.type(person, "Old");
    expect(await screen.findByText("No one with that name")).toBeVisible();
    expect(within(dialog).getByRole("button", { name: "Hide people" })).toBeVisible();
    await userEvent.clear(person);
    setTime("Start", "2026-10-24T08:00");
    setTime("End", "2026-10-24T12:00");
    await userEvent.type(within(dialog).getByLabelText(/^Reason/), "Forgot to clock");
    await userEvent.click(within(dialog).getByRole("button", { name: "Save" }));

    expect(await within(dialog).findByText("Choose a person.")).toBeVisible();
    expect(sentTo(server, "POST", "/attendance/shifts")).toHaveLength(0);
  });

  it("correct only what changed, with the version read", async () => {
    const server = shiftsServer({
      [`PATCH /api/v1/attendance/shifts/${annaShift.shiftId}`]: () =>
        json(200, { ...annaShift, corrected: true, version: "4" }),
    });
    renderApp(page, server);

    await userEvent.click(
      await screen.findByRole("button", {
        name: /^Correct the shift of Anna Keller on Tue, Oct 20, 8:00\sAM – 5:00\sPM$/,
      }),
    );
    const dialog = await screen.findByRole("dialog", { name: "Correct a shift" });
    expect(within(dialog).getByText(/^Currently: 8:00\sAM – 5:00\sPM$/)).toBeVisible();
    expect(within(dialog).getByLabelText(/^Start/)).toHaveValue("2026-10-20T08:00");
    setTime("End", "2026-10-20T16:30");
    await userEvent.type(within(dialog).getByLabelText(/^Reason/), "Left earlier");
    await userEvent.click(within(dialog).getByRole("button", { name: "Save" }));

    expect(await screen.findByText("Shift corrected.")).toBeVisible();
    const notice = screen.getByText("Shift corrected.").closest("output");
    expect(notice).toHaveFocus();
    await userEvent.click(screen.getByRole("button", { name: "Close" }));
    expect(screen.queryByText("Shift corrected.")).not.toBeInTheDocument();
    expect(notice).toHaveFocus();
    const sent = sentTo(server, "PATCH", annaShift.shiftId)[0] ?? never();
    expect(sent.headers.get("If-Match")).toBe('"3"');
    expect(await readBody(sent)).toEqual({ reason: "Left earlier", end: "2026-10-20T16:30" });
  });

  it("refuse a half-typed end of an open shift instead of saving without it", async () => {
    const server = shiftsServer();
    renderApp(`${page}&person=${lea}`, server);

    await userEvent.click(
      await screen.findByRole("button", { name: /^Correct the shift of Lea Frei/ }),
    );
    const dialog = await screen.findByRole("dialog", { name: "Correct a shift" });
    setTime("Start", "2026-10-22T08:30");
    const end = within(dialog).getByLabelText(/^End/);
    Object.defineProperty(end, "validity", { configurable: true, value: { badInput: true } });
    await userEvent.type(within(dialog).getByLabelText(/^Reason/), "Forgot to clock out");
    await userEvent.click(within(dialog).getByRole("button", { name: "Save" }));

    expect(await within(dialog).findByText("Enter a date and time.")).toBeVisible();
    expect(end).toHaveFocus();
    expect(sentTo(server, "PATCH", leaShift.shiftId)).toHaveLength(0);
  });

  it("say when a correction changes nothing", async () => {
    const server = shiftsServer();
    renderApp(page, server);

    await userEvent.click(
      await screen.findByRole("button", {
        name: /^Correct the shift of Anna Keller on Tue, Oct 20, 8:00\sAM – 5:00\sPM$/,
      }),
    );
    const dialog = await screen.findByRole("dialog", { name: "Correct a shift" });
    await userEvent.type(within(dialog).getByLabelText(/^Reason/), "Nothing");
    await userEvent.click(within(dialog).getByRole("button", { name: "Save" }));

    expect(await within(dialog).findByText("Change the start, the end or both.")).toBeVisible();
    expect(sentTo(server, "PATCH", annaShift.shiftId)).toHaveLength(0);
  });

  it("refuse to clear the end of a closed shift", async () => {
    const server = shiftsServer();
    renderApp(page, server);

    await userEvent.click(
      await screen.findByRole("button", {
        name: /^Correct the shift of Anna Keller on Tue, Oct 20, 8:00\sAM – 5:00\sPM$/,
      }),
    );
    const dialog = await screen.findByRole("dialog", { name: "Correct a shift" });
    setTime("Start", "2026-10-20T07:45");
    setTime("End", "");
    await userEvent.type(within(dialog).getByLabelText(/^Reason/), "Came earlier");
    await userEvent.click(within(dialog).getByRole("button", { name: "Save" }));

    expect(await within(dialog).findByText("Enter a date and time.")).toBeVisible();
    expect(within(dialog).getByLabelText(/^End/)).toHaveFocus();
    expect(sentTo(server, "PATCH", annaShift.shiftId)).toHaveLength(0);
  });

  it("reload a shift someone changed meanwhile, show its new times where nothing was typed, and save on the new version", async () => {
    let patches = 0;
    const server = shiftsServer({
      [`PATCH /api/v1/attendance/shifts/${annaShift.shiftId}`]: () => {
        patches += 1;
        return patches === 1
          ? problem(412, "stale-version")
          : json(200, { ...annaShift, corrected: true, version: "5" });
      },
      [`GET /api/v1/attendance/shifts/${annaShift.shiftId}/history`]: () =>
        json(200, {
          shift: {
            ...annaShift,
            clockIn: { ...annaShift.clockIn, utc: "2026-10-20T05:30:00Z" },
            corrected: true,
            version: "4",
          },
          punches: [],
          corrections: [],
        }),
    });
    renderApp(page, server);

    await userEvent.click(
      await screen.findByRole("button", {
        name: /^Correct the shift of Anna Keller on Tue, Oct 20, 8:00\sAM – 5:00\sPM$/,
      }),
    );
    const dialog = await screen.findByRole("dialog", { name: "Correct a shift" });
    setTime("End", "2026-10-20T16:30");
    await userEvent.type(within(dialog).getByLabelText(/^Reason/), "Left earlier");
    await userEvent.click(within(dialog).getByRole("button", { name: "Save" }));

    expect(
      await within(dialog).findByText(/^This shift has changed since it was loaded\./),
    ).toBeVisible();
    expect(within(dialog).getByText(/^Currently: 7:30\sAM – 5:00\sPM$/)).toBeVisible();
    expect(within(dialog).getByLabelText(/^Start/)).toHaveValue("2026-10-20T07:30");
    expect(within(dialog).getByLabelText(/^End/)).toHaveValue("2026-10-20T16:30");
    expect(within(dialog).getByLabelText(/^Reason/)).toHaveValue("Left earlier");
    await userEvent.click(within(dialog).getByRole("button", { name: "Save" }));

    expect(await screen.findByText("Shift corrected.")).toBeVisible();
    const [first, second] = sentTo(server, "PATCH", annaShift.shiftId);
    expect(first?.headers.get("If-Match")).toBe('"3"');
    expect(second?.headers.get("If-Match")).toBe('"4"');
    expect(await readBody(second ?? never())).toEqual({
      reason: "Left earlier",
      end: "2026-10-20T16:30",
    });
  });

  it("send a start the manager puts back after a reload", async () => {
    let patches = 0;
    const server = shiftsServer({
      [`PATCH /api/v1/attendance/shifts/${annaShift.shiftId}`]: () => {
        patches += 1;
        return patches === 1
          ? problem(412, "stale-version")
          : json(200, { ...annaShift, corrected: true, version: "5" });
      },
      [`GET /api/v1/attendance/shifts/${annaShift.shiftId}/history`]: () =>
        json(200, {
          shift: {
            ...annaShift,
            clockIn: { ...annaShift.clockIn, utc: "2026-10-20T05:30:00Z" },
            corrected: true,
            version: "4",
          },
          punches: [],
          corrections: [],
        }),
    });
    renderApp(page, server);

    await userEvent.click(
      await screen.findByRole("button", {
        name: /^Correct the shift of Anna Keller on Tue, Oct 20, 8:00\sAM – 5:00\sPM$/,
      }),
    );
    const dialog = await screen.findByRole("dialog", { name: "Correct a shift" });
    setTime("End", "2026-10-20T16:30");
    await userEvent.type(within(dialog).getByLabelText(/^Reason/), "Left earlier");
    await userEvent.click(within(dialog).getByRole("button", { name: "Save" }));
    await within(dialog).findByText(/^This shift has changed since it was loaded\./);
    setTime("Start", "2026-10-20T08:00");
    await userEvent.click(within(dialog).getByRole("button", { name: "Save" }));

    expect(await screen.findByText("Shift corrected.")).toBeVisible();
    const second = sentTo(server, "PATCH", annaShift.shiftId)[1] ?? never();
    expect(await readBody(second)).toEqual({
      reason: "Left earlier",
      start: "2026-10-20T08:00",
      end: "2026-10-20T16:30",
    });
  });

  it("void a shift with a reason, after saying what voiding means", async () => {
    const server = shiftsServer({
      [`POST /api/v1/attendance/shifts/${benShift.shiftId}/void`]: () =>
        json(200, { ...benShift, status: "Voided", version: "4" }),
    });
    renderApp(page, server);

    await userEvent.click(
      await screen.findByRole("button", {
        name: /^Void the shift of Ben Huber on Wed, Oct 21, 8:30\sAM – 4:30\sPM$/,
      }),
    );
    const dialog = await screen.findByRole("dialog", { name: "Void a shift" });
    expect(
      within(dialog).getByText("A voided shift stays in the history but no longer counts."),
    ).toBeVisible();
    await userEvent.click(within(dialog).getByRole("button", { name: "Void shift" }));
    expect(
      await within(dialog).findByText("Give a reason of at most 500 characters."),
    ).toBeVisible();
    await userEvent.type(within(dialog).getByLabelText(/^Reason/), "Entered twice");
    await userEvent.click(within(dialog).getByRole("button", { name: "Void shift" }));

    expect(await screen.findByText("Shift voided.")).toBeVisible();
    expect(screen.getByText("Shift voided.").closest("output")).toHaveFocus();
    expect(screen.getByText("Shift voided.").closest(".MuiAlert-root")).not.toHaveAttribute(
      "tabindex",
    );
    const sent = sentTo(server, "POST", `${benShift.shiftId}/void`)[0] ?? never();
    expect(sent.headers.get("If-Match")).toBe('"3"');
    expect(await readBody(sent)).toEqual({ reason: "Entered twice" });
  });

  it("say so when a colleague voided the shift meanwhile", async () => {
    renderApp(
      page,
      shiftsServer({
        [`POST /api/v1/attendance/shifts/${benShift.shiftId}/void`]: () =>
          problem(412, "stale-version"),
        [`GET /api/v1/attendance/shifts/${benShift.shiftId}/history`]: () =>
          json(200, {
            shift: { ...benShift, status: "Voided", version: "4" },
            punches: [],
            corrections: [],
          }),
      }),
    );

    await userEvent.click(
      await screen.findByRole("button", {
        name: /^Void the shift of Ben Huber on Wed, Oct 21, 8:30\sAM – 4:30\sPM$/,
      }),
    );
    const dialog = await screen.findByRole("dialog", { name: "Void a shift" });
    await userEvent.type(within(dialog).getByLabelText(/^Reason/), "Entered twice");
    await userEvent.click(within(dialog).getByRole("button", { name: "Void shift" }));

    expect(await within(dialog).findByRole("alert")).toHaveTextContent(
      "This shift is voided and cannot be changed.",
    );
    expect(within(dialog).queryByText(/^This shift has changed/)).not.toBeInTheDocument();
  });

  it("show an overlap as a problem of the whole change", async () => {
    renderApp(
      page,
      shiftsServer({ "POST /api/v1/attendance/shifts": () => problem(409, "shift-overlaps") }),
    );
    const dialog = await openAddDialog();
    setTime("Start", "2026-10-20T09:00");
    setTime("End", "2026-10-20T10:00");

    await userEvent.click(within(dialog).getByRole("button", { name: "Save" }));

    expect(await within(dialog).findByRole("alert")).toHaveTextContent(
      "Another shift of this person overlaps these times.",
    );
  });

  it("open a shift's history with the way back to the team", async () => {
    const { router } = renderApp(
      page,
      shiftsServer({
        [`GET /api/v1/attendance/shifts/${annaShift.shiftId}/history`]: () =>
          json(200, { shift: annaShift, punches: [], corrections: [] }),
      }),
    );

    await userEvent.click(
      await screen.findByRole("link", {
        name: /^History of the shift of Anna Keller on Tue, Oct 20, 8:00\sAM – 5:00\sPM$/,
      }),
    );

    const back = await screen.findByRole("link", { name: "To the team" });
    await userEvent.click(back);
    await waitFor(() => {
      expect(router.state.location.pathname).toBe("/team/shifts");
    });
    expect(router.state.location.search).toBe("?view=week&date=2026-10-21");
  });
});
