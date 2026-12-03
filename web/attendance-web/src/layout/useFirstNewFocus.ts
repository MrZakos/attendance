import { useRef, useState } from "react";

export function useFirstNewFocus() {
  const [target, setTarget] = useState<string>();
  const focused = useRef(false);

  const focusOnce = (id: string | undefined) => {
    focused.current = false;
    setTarget(id);
  };

  const forget = () => {
    setTarget(undefined);
  };

  const focusRef = (element: HTMLElement | null) => {
    if (element !== null && !focused.current) {
      focused.current = true;
      element.focus();
    }
  };

  return { target, focusOnce, forget, focusRef };
}
