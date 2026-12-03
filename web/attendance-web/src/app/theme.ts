import { createTheme } from "@mui/material/styles";

export const brandBlue = "#1F4E79";

export const touchTarget = 48;

export const theme = createTheme({
  palette: {
    primary: { main: brandBlue },
    warning: { main: "#B25000" },
    info: { main: "#0277BD" },
  },
  components: {
    MuiCssBaseline: {
      styleOverrides: {
        "@media print": {
          "body:has([data-print]) *": { visibility: "hidden" },
          "body:has([data-print]) [data-print], body:has([data-print]) [data-print] *": {
            visibility: "visible",
          },
          "[data-print]": { position: "absolute", top: 0, left: 0, right: 0 },
        },
        "@media (prefers-reduced-motion: reduce)": {
          "*, *::before, *::after": {
            animationDuration: "0.01ms !important",
            animationIterationCount: "1 !important",
            transitionDuration: "0.01ms !important",
            scrollBehavior: "auto !important",
          },
        },
      },
    },
    MuiButton: {
      styleOverrides: { root: { minHeight: touchTarget } },
    },
    MuiIconButton: {
      styleOverrides: { root: { minWidth: touchTarget, minHeight: touchTarget } },
    },
    MuiRadio: {
      styleOverrides: { root: { padding: 12 } },
    },
    MuiMenuItem: {
      styleOverrides: { root: { minHeight: touchTarget } },
    },
    MuiToggleButton: {
      styleOverrides: { root: { minHeight: touchTarget } },
    },
  },
});
