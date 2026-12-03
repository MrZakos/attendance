import type { Send } from "../api/client";

export type Handler = (request: Request) => Response | Promise<Response>;

export type FakeServer = {
  send: Send;
  requests: Request[];
  routes: Record<string, Handler>;
};

export const testOrigin = "http://localhost:3000";

export function json(
  status: number,
  body: unknown,
  headers: Record<string, string> = {},
): Response {
  return new Response(JSON.stringify(body), {
    status,
    headers: { "Content-Type": "application/json", ...headers },
  });
}

export function problem(
  status: number,
  code: string,
  headers: Record<string, string> = {},
): Response {
  return new Response(JSON.stringify({ status, code, title: code }), {
    status,
    headers: { "Content-Type": "application/problem+json", ...headers },
  });
}

export async function readBody(request: Request): Promise<Record<string, unknown>> {
  const body: unknown = await request.json();
  return typeof body === "object" && body !== null ? Object.fromEntries(Object.entries(body)) : {};
}

export function noContent(): Response {
  return new Response(null, { status: 204 });
}

export function fakeServer(routes: Record<string, Handler>): FakeServer {
  const requests: Request[] = [];
  const send: Send = async (request) => {
    requests.push(request.clone());
    const handler = routes[`${request.method} ${new URL(request.url).pathname}`];
    return handler === undefined ? problem(404, "not-found") : handler(request);
  };
  return { send, requests, routes };
}

export function antiforgeryTokens(): Handler {
  let issued = 0;
  return () => {
    issued += 1;
    return json(200, { token: `token-${issued}`, headerName: "X-XSRF-TOKEN" });
  };
}

export const anonymousSession = {
  signedIn: false,
  userId: null,
  signInName: null,
  displayName: null,
  roles: [],
  company: null,
  companyName: null,
  timeZone: null,
  signedInAt: null,
  mfaRequired: false,
  mfaEnrolled: false,
  mfaSatisfied: false,
  authenticatorEnabled: false,
  recoveryCodesLeft: 0,
};

export const employeeSession = {
  ...anonymousSession,
  signedIn: true,
  userId: "6f1c2c6e-2a4b-4f5e-9a51-0e7d3b9b1a99",
  signInName: "employee@demo",
  displayName: "Demo employee",
  roles: ["Employee"],
  company: "44454d4f-0000-4000-8000-000000000001",
  companyName: "Demo AG",
  timeZone: "Europe/Zurich",
  signedInAt: "2026-07-01T06:30:00Z",
  mfaSatisfied: true,
};

export const operatorSession = {
  ...anonymousSession,
  signedIn: true,
  userId: "6f1c2c6e-2a4b-4f5e-9a51-0e7d3b9b1a98",
  signInName: "demo@platform",
  displayName: "Demo operator",
  roles: ["Operator"],
  signedInAt: "2026-07-01T06:30:00Z",
  mfaRequired: true,
  mfaEnrolled: true,
  mfaSatisfied: true,
  authenticatorEnabled: true,
  recoveryCodesLeft: 10,
};

export const adminSession = {
  ...employeeSession,
  userId: "6f1c2c6e-2a4b-4f5e-9a51-0e7d3b9b1a96",
  signInName: "admin@demo",
  displayName: "Demo admin",
  roles: ["CompanyAdmin"],
  mfaRequired: true,
  mfaEnrolled: true,
  authenticatorEnabled: true,
  recoveryCodesLeft: 10,
};

export const managerSession = {
  ...employeeSession,
  userId: "6f1c2c6e-2a4b-4f5e-9a51-0e7d3b9b1a95",
  signInName: "manager@demo",
  displayName: "Demo manager",
  roles: ["Employee", "Manager"],
  mfaRequired: true,
  mfaEnrolled: true,
  authenticatorEnabled: true,
  recoveryCodesLeft: 10,
};

export const leadSession = {
  ...managerSession,
  userId: "6f1c2c6e-2a4b-4f5e-9a51-0e7d3b9b1a94",
  signInName: "lead@demo",
  displayName: "Demo lead",
  roles: ["Manager"],
};

export const enrolmentSession = {
  ...employeeSession,
  signInName: "admin@demo",
  displayName: "Demo admin",
  roles: ["CompanyAdmin"],
  mfaRequired: true,
  mfaSatisfied: false,
};
