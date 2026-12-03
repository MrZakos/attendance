import "@testing-library/jest-dom/vitest";
import { cleanup } from "@testing-library/react";
import { afterEach } from "vitest";
import { matchMedia, setWideScreen } from "./screenWidth";

Object.defineProperty(window, "matchMedia", { configurable: true, value: matchMedia });

afterEach(() => {
  cleanup();
  setWideScreen(false);
  for (const style of document.head.querySelectorAll("style[data-emotion]")) {
    style.remove();
  }
});
