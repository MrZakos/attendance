import Button from "@mui/material/Button";
import Card from "@mui/material/Card";
import CardActions from "@mui/material/CardActions";
import CardContent from "@mui/material/CardContent";
import Container from "@mui/material/Container";
import Typography from "@mui/material/Typography";
import { useTranslation } from "react-i18next";
import { SignOutFailure } from "./SignOutFailure";
import { useSignOut } from "./useSignOut";

export function SecondStepNotice() {
  const { t } = useTranslation();
  const { signOut, signingOut, failure, dismissFailure } = useSignOut();

  return (
    <Container maxWidth="sm" sx={{ py: 3 }}>
      <Card variant="outlined">
        <CardContent>
          <Typography variant="h5" component="h1" gutterBottom>
            {t("secondStep.title")}
          </Typography>
          <Typography>{t("secondStep.body")}</Typography>
        </CardContent>
        <CardActions>
          <Button variant="contained" disabled={signingOut} onClick={signOut}>
            {t("account.signOut")}
          </Button>
        </CardActions>
      </Card>
      <SignOutFailure failure={failure} onClose={dismissFailure} />
    </Container>
  );
}
