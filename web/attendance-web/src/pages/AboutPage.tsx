import Container from "@mui/material/Container";
import Link from "@mui/material/Link";
import List from "@mui/material/List";
import ListItem from "@mui/material/ListItem";
import Typography from "@mui/material/Typography";
import { useTranslation } from "react-i18next";

export const timeNowAddress = "https://time.now";

export const timeFooAddress = "https://time.foo";

export function AboutPage() {
  const { t } = useTranslation();
  return (
    <Container maxWidth="md" sx={{ py: 3 }}>
      <Typography variant="h4" component="h1" gutterBottom>
        {t("about.title")}
      </Typography>
      <Typography sx={{ mb: 2 }}>{t("about.purpose")}</Typography>
      <Typography sx={{ mb: 3 }}>{t("about.timeSources")}</Typography>
      <Typography variant="h6" component="h2">
        {t("about.credits")}
      </Typography>
      <List>
        <ListItem disableGutters>
          <Link href={timeNowAddress}>{t("about.timeNowCredit")}</Link>
        </ListItem>
        <ListItem disableGutters>
          <Link href={timeFooAddress}>{t("about.timeFooCredit")}</Link>
        </ListItem>
      </List>
    </Container>
  );
}
