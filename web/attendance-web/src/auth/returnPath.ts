export const signInPath = "/sign-in";

export function safeReturnPath(value: string | null, origin: string): string {
  if (value === null || !value.startsWith("/")) {
    return "/";
  }

  try {
    const url = new URL(value, origin);
    const isSignIn = url.pathname === signInPath || url.pathname.startsWith(`${signInPath}/`);
    return url.origin === origin && !isSignIn ? `${url.pathname}${url.search}${url.hash}` : "/";
  } catch {
    return "/";
  }
}

export function signInLocation(returnTo: string): string {
  return returnTo === "/" ? signInPath : `${signInPath}?returnTo=${encodeURIComponent(returnTo)}`;
}
