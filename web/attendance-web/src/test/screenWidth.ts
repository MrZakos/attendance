let wide = false;

export function setWideScreen(value: boolean): void {
  wide = value;
}

export function matchMedia(query: string): MediaQueryList {
  return {
    matches: wide,
    media: query,
    onchange: null,
    addEventListener: () => undefined,
    removeEventListener: () => undefined,
    addListener: () => undefined,
    removeListener: () => undefined,
    dispatchEvent: () => false,
  };
}
