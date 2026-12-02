import { z } from "../app/validation";
import enProblems from "../i18n/en/problems.json";

const problemSchema = z.object({
  code: z.string(),
  title: z.string().nullish(),
  status: z.number().nullish(),
  errors: z.record(z.string(), z.array(z.string())).optional(),
});

export type Problem = z.infer<typeof problemSchema>;

export type ProblemCode = keyof (typeof enProblems)["codes"];

export type Failure =
  | { kind: "network" }
  | {
      kind: "problem";
      status: number;
      code: ProblemCode | undefined;
      retryAfterSeconds: number | undefined;
    };

export class FailureError extends Error {
  readonly failure: Failure;

  constructor(failure: Failure) {
    super(
      failure.kind === "network"
        ? "The server could not be reached."
        : `The server answered ${failure.status}.`,
    );
    this.name = "FailureError";
    this.failure = failure;
  }
}

export function failureFromError(error: unknown): Failure {
  return error instanceof FailureError ? error.failure : { kind: "network" };
}

export function readProblem(body: unknown): Problem | undefined {
  const parsed = problemSchema.safeParse(body);
  return parsed.success ? parsed.data : undefined;
}

const problemCodes: ReadonlySet<string> = new Set(Object.keys(enProblems.codes));

function isProblemCode(code: string): code is ProblemCode {
  return problemCodes.has(code);
}

export function knownCode(code: string | undefined): ProblemCode | undefined {
  return code !== undefined && isProblemCode(code) ? code : undefined;
}

export function retryAfterSeconds(response: Response): number | undefined {
  const header = response.headers.get("Retry-After");
  if (header === null || !/^\d+$/.test(header.trim())) {
    return undefined;
  }

  return Number.parseInt(header, 10);
}

export function failureOf(response: Response, body: unknown): Failure {
  return {
    kind: "problem",
    status: response.status,
    code: knownCode(readProblem(body)?.code),
    retryAfterSeconds: retryAfterSeconds(response),
  };
}
