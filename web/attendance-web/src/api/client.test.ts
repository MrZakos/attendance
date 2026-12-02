import { describe, expect, it, vi } from "vitest";
import {
  antiforgeryTokens,
  fakeServer,
  json,
  noContent,
  problem,
  testOrigin,
} from "../test/fakeServer";
import { createApi } from "./client";
import { FailureError } from "./problems";

const header = "X-XSRF-TOKEN";

function tokensSent(requests: Request[]): (string | null)[] {
  return requests
    .filter((request) => request.method !== "GET")
    .map((request) => request.headers.get(header));
}

describe("the antiforgery token", () => {
  it("is fetched once and shared by writes that run at the same time", async () => {
    const server = fakeServer({
      "GET /auth/antiforgery": antiforgeryTokens(),
      "POST /auth/sign-out": noContent,
    });
    const { api } = createApi({ baseUrl: testOrigin, send: server.send });

    await Promise.all([
      api.POST("/auth/sign-out"),
      api.POST("/auth/sign-out"),
      api.POST("/auth/sign-out"),
    ]);

    expect(
      server.requests.filter((request) => request.url.endsWith("/auth/antiforgery")),
    ).toHaveLength(1);
    expect(tokensSent(server.requests)).toEqual(["token-1", "token-1", "token-1"]);
  });

  it("is not sent with reads", async () => {
    const server = fakeServer({ "GET /auth/session": () => json(200, {}) });
    const { api } = createApi({ baseUrl: testOrigin, send: server.send });

    await api.GET("/auth/session");

    expect(server.requests).toHaveLength(1);
    expect(server.requests[0]?.headers.get(header)).toBeNull();
  });

  it("is fetched again and the write retried once when the API refuses it", async () => {
    let refusals = 0;
    const server = fakeServer({
      "GET /auth/antiforgery": antiforgeryTokens(),
      "POST /auth/sign-in": async (request) => {
        if (request.headers.get(header) === "token-1") {
          refusals += 1;
          return problem(400, "antiforgery-invalid");
        }

        return json(200, { next: "signed-in", body: await request.json() });
      },
    });
    const { api } = createApi({ baseUrl: testOrigin, send: server.send });

    const { data } = await api.POST("/auth/sign-in", { body: { signInName: "a", password: "b" } });

    expect(refusals).toBe(1);
    expect(data).toEqual({ next: "signed-in", body: { signInName: "a", password: "b" } });
    expect(tokensSent(server.requests)).toEqual(["token-1", "token-2"]);
  });

  it("is retried only once", async () => {
    const server = fakeServer({
      "GET /auth/antiforgery": antiforgeryTokens(),
      "POST /auth/sign-out": () => problem(400, "antiforgery-invalid"),
    });
    const { api } = createApi({ baseUrl: testOrigin, send: server.send });

    const { response } = await api.POST("/auth/sign-out");

    expect(response.status).toBe(400);
    expect(tokensSent(server.requests)).toEqual(["token-1", "token-2"]);
  });

  it("is dropped after a 401, and the app is told", async () => {
    const onUnauthorized = vi.fn<() => void>();
    let signedIn = true;
    const server = fakeServer({
      "GET /auth/antiforgery": antiforgeryTokens(),
      "POST /auth/sign-out": () =>
        signedIn ? noContent() : problem(401, "authentication-required"),
    });
    const { api } = createApi({ baseUrl: testOrigin, send: server.send, onUnauthorized });

    await api.POST("/auth/sign-out");
    signedIn = false;
    await api.POST("/auth/sign-out");
    await api.POST("/auth/sign-out");

    expect(onUnauthorized).toHaveBeenCalledTimes(2);
    expect(tokensSent(server.requests)).toEqual(["token-1", "token-1", "token-2"]);
  });

  it("is dropped on request, so the next write fetches a new one", async () => {
    const server = fakeServer({
      "GET /auth/antiforgery": antiforgeryTokens(),
      "POST /auth/sign-out": noContent,
    });
    const { api, antiforgery } = createApi({ baseUrl: testOrigin, send: server.send });

    await api.POST("/auth/sign-out");
    antiforgery.forget();
    await api.POST("/auth/sign-out");

    expect(tokensSent(server.requests)).toEqual(["token-1", "token-2"]);
  });

  it("is fetched again after a failed fetch", async () => {
    let attempts = 0;
    const tokens = antiforgeryTokens();
    const server = fakeServer({
      "GET /auth/antiforgery": (request) => {
        attempts += 1;
        return attempts === 1 ? problem(503, "service-unavailable") : tokens(request);
      },
      "POST /auth/sign-out": noContent,
    });
    const { api } = createApi({ baseUrl: testOrigin, send: server.send });

    await expect(api.POST("/auth/sign-out")).rejects.toBeInstanceOf(FailureError);
    await api.POST("/auth/sign-out");

    expect(tokensSent(server.requests)).toEqual(["token-1"]);
  });
});
