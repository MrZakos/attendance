import createClient, { type Client } from "openapi-fetch";
import { readProblem } from "./problems";
import type { paths } from "./schema";

export type ApiClient = Client<paths>;

export type Send = (request: Request) => Promise<Response>;

export type AntiforgeryToken = { token: string; headerName: string };

export type Antiforgery = {
  token: () => Promise<AntiforgeryToken>;
  forget: () => void;
};

export type ApiOptions = {
  baseUrl: string;
  send?: Send;
  onUnauthorized?: () => void;
};

const stateChanging = new Set(["POST", "PUT", "PATCH", "DELETE"]);

export const antiforgeryInvalid = "antiforgery-invalid";

export function createApi({
  baseUrl,
  send = (request) => fetch(request),
  onUnauthorized,
}: ApiOptions): {
  api: ApiClient;
  antiforgery: Antiforgery;
} {
  const plain = createClient<paths>({ baseUrl, fetch: send });
  const antiforgery = sharedToken(async () => {
    const { data, response } = await plain.GET("/auth/antiforgery");
    if (data === undefined) {
      throw new Error(`The antiforgery token could not be read (HTTP ${response.status}).`);
    }

    return data;
  });

  const withToken = async (request: Request): Promise<Response> => {
    const { token, headerName } = await antiforgery.token();
    request.headers.set(headerName, token);
    return send(request);
  };

  const observe = (response: Response): Response => {
    if (response.status === 401) {
      antiforgery.forget();
      onUnauthorized?.();
    }

    return response;
  };

  const guarded: Send = async (request) => {
    if (!stateChanging.has(request.method)) {
      return observe(await send(request));
    }

    const spare = request.clone();
    const first = await withToken(request);
    if (!(await refusedForAntiforgery(first))) {
      return observe(first);
    }

    antiforgery.forget();
    return observe(await withToken(spare));
  };

  return { api: createClient<paths>({ baseUrl, fetch: guarded }), antiforgery };
}

function sharedToken(read: () => Promise<AntiforgeryToken>): Antiforgery {
  let pending: Promise<AntiforgeryToken> | undefined;
  return {
    token: () => {
      if (pending === undefined) {
        const attempt: Promise<AntiforgeryToken> = read().catch((error: unknown) => {
          if (pending === attempt) {
            pending = undefined;
          }

          throw error;
        });
        pending = attempt;
      }

      return pending;
    },
    forget: () => {
      pending = undefined;
    },
  };
}

async function refusedForAntiforgery(response: Response): Promise<boolean> {
  if (response.status !== 400) {
    return false;
  }

  const body: unknown = await response
    .clone()
    .json()
    .catch(() => undefined);
  return readProblem(body)?.code === antiforgeryInvalid;
}
