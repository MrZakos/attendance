import Typography from "@mui/material/Typography";
import { useEffect, useRef, type ReactNode } from "react";

export function StepHeading({
  focus,
  id,
  variant = "h6",
  children,
}: {
  focus: boolean;
  id?: string;
  variant?: "h5" | "h6";
  children: ReactNode;
}) {
  const heading = useRef<HTMLHeadingElement>(null);

  useEffect(() => {
    if (focus) {
      heading.current?.focus();
    }
  }, [focus]);

  return (
    <Typography ref={heading} id={id} variant={variant} component="h2" tabIndex={-1}>
      {children}
    </Typography>
  );
}
