import { useCallback, useEffect, useState } from "react";

export function useNow(always: boolean, until?: number): [number, () => void] {
  const [now, setNow] = useState(() => Date.now());
  const refresh = useCallback(() => setNow(Date.now()), []);

  useEffect(() => {
    if (!always && until === undefined) {
      return undefined;
    }

    const timer = window.setInterval(() => {
      const current = Date.now();
      setNow(current);
      if (!always && until !== undefined && current >= until) {
        window.clearInterval(timer);
      }
    }, 1000);
    return () => window.clearInterval(timer);
  }, [always, until]);

  return [now, refresh];
}
