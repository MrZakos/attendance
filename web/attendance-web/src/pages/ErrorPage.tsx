import Button from "@mui/material/Button";
import Container from "@mui/material/Container";
import Typography from "@mui/material/Typography";
import { useTranslation } from "react-i18next";

export function ErrorPage() {
  const { t } = useTranslation();
  return (
    <Container component="main" maxWidth="sm" sx={{ py: 4 }}>
      <Typography variant="h4" component="h1" gutterBottom>
        {t("error.title")}
      </Typography>
      <Typography sx={{ mb: 2 }}>{t("error.body")}</Typography>
      <Button variant="contained" onClick={() => window.location.reload()}>
        {t("error.reload")}
      </Button>
    </Container>
  );
}
