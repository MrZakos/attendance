import Button from "@mui/material/Button";
import Stack from "@mui/material/Stack";
import { useTranslation } from "react-i18next";
import { failureFromError } from "../api/problems";
import { ProblemAlert } from "../auth/ProblemAlert";

export function LoadMore({
  label,
  pages,
  onLoad,
}: {
  label: string;
  pages: {
    hasNextPage: boolean;
    isFetchingNextPage: boolean;
    isFetchNextPageError: boolean;
    error: Error | null;
  };
  onLoad: () => void;
}) {
  const { t } = useTranslation();
  if (!pages.hasNextPage) {
    return null;
  }

  const busy = pages.isFetchingNextPage;
  return (
    <Stack spacing={1.5}>
      {pages.isFetchNextPageError && !busy && pages.error !== null && (
        <ProblemAlert failure={failureFromError(pages.error)} />
      )}
      <Button
        variant="outlined"
        aria-disabled={busy}
        sx={[{ alignSelf: "center" }, busy && { opacity: 0.65 }]}
        onClick={() => {
          if (!busy) {
            onLoad();
          }
        }}
      >
        {busy ? t("loading") : label}
      </Button>
    </Stack>
  );
}
