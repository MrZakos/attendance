const revokeAfterMilliseconds = 40_000;

export function saveFile(contents: Blob, name: string): void {
  const address = URL.createObjectURL(contents);
  const link = document.createElement("a");
  link.href = address;
  link.download = name;
  link.hidden = true;
  document.body.append(link);
  link.click();
  link.remove();
  window.setTimeout(() => URL.revokeObjectURL(address), revokeAfterMilliseconds);
}

const attachmentName = /filename\*?=(?:UTF-8'')?"?([^";]+)"?/i;

export function attachmentNameOf(response: Response, fallback: string): string {
  const match = attachmentName.exec(response.headers.get("Content-Disposition") ?? "");
  return match?.[1] === undefined ? fallback : decodeURIComponent(match[1]);
}
