import { useCallback, useEffect, useState } from "react";

export function useNow(running: boolean, everyMilliseconds = 1000): [number, () => void] {
  const [now, setNow] = useState(() => Date.now());
  const refresh = useCallback(() => setNow(Date.now()), []);

  useEffect(() => {
    if (!running) {
      return undefined;
    }

    const timer = window.setInterval(refresh, everyMilliseconds);
    return () => window.clearInterval(timer);
  }, [running, everyMilliseconds, refresh]);

  return [now, refresh];
}
