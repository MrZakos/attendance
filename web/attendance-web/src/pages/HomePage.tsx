import Box from "@mui/material/Box";
import Card from "@mui/material/Card";
import CardContent from "@mui/material/CardContent";
import Container from "@mui/material/Container";
import Typography from "@mui/material/Typography";
import type { ReactNode } from "react";
import { useTranslation } from "react-i18next";
import { Navigate } from "react-router";
import { displayTimeZone, knownRoles, useSession } from "../auth/session";
import { formatDateTime } from "../format/dateTime";
import { companyRoles } from "../layout/navigation";

export function HomePage() {
  const { t, i18n } = useTranslation();
  const { data } = useSession();
  if (data?.signedIn !== true) {
    return null;
  }

  if (!knownRoles(data).some((role) => companyRoles.includes(role))) {
    return <Navigate to="/platform/companies" replace />;
  }

  if (data.roles.includes("Employee")) {
    return <Navigate to="/clock" replace />;
  }

  if (data.roles.includes("CompanyAdmin")) {
    return <Navigate to="/admin/employees" replace />;
  }

  const zone = displayTimeZone(data);
  const name = data.displayName ?? data.signInName ?? "";

  return (
    <Container maxWidth="md" sx={{ py: 3 }}>
      <Typography variant="h4" component="h1" gutterBottom>
        {t("home.welcome", { name })}
      </Typography>
      <Card variant="outlined">
        <CardContent>
          <Box
            component="dl"
            sx={{
              display: "grid",
              gridTemplateColumns: { xs: "1fr", sm: "max-content 1fr" },
              columnGap: 3,
              rowGap: { xs: 0.5, sm: 1.5 },
              m: 0,
            }}
          >
            {data.companyName !== null && <Fact term={t("home.company")}>{data.companyName}</Fact>}
            <Fact term={t("home.roles")}>
              {knownRoles(data)
                .map((role) => t(`roles.${role}`))
                .join(", ")}
            </Fact>
            {data.signedInAt !== null && (
              <Fact term={t("home.signedInAt")}>
                {formatDateTime(data.signedInAt, zone, i18n.language)}
              </Fact>
            )}
          </Box>
          <Typography variant="body2" color="text.secondary" sx={{ mt: 2 }}>
            {t("home.timeZone", { timeZone: zone })}
          </Typography>
        </CardContent>
      </Card>
    </Container>
  );
}

function Fact({ term, children }: { term: string; children: ReactNode }) {
  return (
    <>
      <Typography component="dt" color="text.secondary">
        {term}
      </Typography>
      <Typography component="dd" sx={{ m: 0, mb: { xs: 1.5, sm: 0 } }}>
        {children}
      </Typography>
    </>
  );
}
