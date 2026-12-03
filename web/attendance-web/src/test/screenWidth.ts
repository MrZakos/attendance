let wide = false;
const listeners = new Set<EventListenerOrEventListenerObject>();

export function setWideScreen(value: boolean): void {
  if (wide === value) {
    return;
  }

  wide = value;
  const change = new Event("change");
  for (const listener of listeners) {
    if (typeof listener === "function") {
      listener(change);
    } else {
      listener.handleEvent(change);
    }
  }
}

function listen(_type: string, listener: EventListenerOrEventListenerObject | null): void {
  if (listener !== null) {
    listeners.add(listener);
  }
}

function forget(_type: string, listener: EventListenerOrEventListenerObject | null): void {
  if (listener !== null) {
    listeners.delete(listener);
  }
}

export function matchMedia(query: string): MediaQueryList {
  return {
    get matches() {
      return wide;
    },
    media: query,
    onchange: null,
    addEventListener: listen,
    removeEventListener: forget,
    addListener: () => undefined,
    removeListener: () => undefined,
    dispatchEvent: () => false,
  };
}
