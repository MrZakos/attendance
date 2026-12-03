export const signInPath = "/sign-in";

export const enrolPath = "/enrol";

export function safeReturnPath(value: string | null, origin: string): string {
  if (value === null || !value.startsWith("/")) {
    return "/";
  }

  try {
    const url = new URL(value, origin);
    const path = url.pathname;
    const leavesTheApp = path.startsWith("//") || path.startsWith("/\\");
    const isSignIn = path === signInPath || path.startsWith(`${signInPath}/`);
    return url.origin === origin && !leavesTheApp && !isSignIn
      ? `${path}${url.search}${url.hash}`
      : "/";
  } catch {
    return "/";
  }
}

export function signInLocation(returnTo: string): string {
  return returnTo === "/" ? signInPath : `${signInPath}?returnTo=${encodeURIComponent(returnTo)}`;
}
