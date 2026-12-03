const sixDigits = /^\d{6}$/;

export function authenticatorCode(typed: string): string | undefined {
  const code = typed.replaceAll(/\s/g, "");
  return sixDigits.test(code) ? code : undefined;
}
