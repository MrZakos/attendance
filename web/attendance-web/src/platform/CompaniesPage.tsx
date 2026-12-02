import Add from "@mui/icons-material/Add";
import Block from "@mui/icons-material/Block";
import CheckCircleOutline from "@mui/icons-material/CheckCircleOutlined";
import Box from "@mui/material/Box";
import Button from "@mui/material/Button";
import Chip from "@mui/material/Chip";
import Container from "@mui/material/Container";
import Paper from "@mui/material/Paper";
import Stack from "@mui/material/Stack";
import Table from "@mui/material/Table";
import TableBody from "@mui/material/TableBody";
import TableCell from "@mui/material/TableCell";
import TableContainer from "@mui/material/TableContainer";
import TableHead from "@mui/material/TableHead";
import TableRow from "@mui/material/TableRow";
import Typography from "@mui/material/Typography";
import { useQuery } from "@tanstack/react-query";
import { useState } from "react";
import { useTranslation } from "react-i18next";
import { FailureError, failureFromError, failureOf } from "../api/problems";
import { useServices } from "../app/services";
import { LoadFailure, Loading } from "../layout/LoadState";
import { InviteAdminDialog, NewCompanyDialog, StatusDialog, type Company } from "./CompanyDialogs";

export const companiesQueryKey = ["platform", "companies"] as const;

export function CompaniesPage() {
  const { t } = useTranslation("platform");
  const { api, queryClient } = useServices();
  const [creating, setCreating] = useState(false);
  const [inviting, setInviting] = useState<Company>();
  const [changing, setChanging] = useState<Company>();
  const companies = useQuery({
    queryKey: companiesQueryKey,
    queryFn: async () => {
      const { data, error, response } = await api.GET("/api/v1/platform/tenants");
      if (data === undefined) {
        throw new FailureError(failureOf(response, error));
      }

      return data;
    },
  });

  const reload = () => void queryClient.invalidateQueries({ queryKey: companiesQueryKey });

  return (
    <Container maxWidth="lg" sx={{ py: 3 }}>
      <Stack
        direction="row"
        sx={{
          mb: 2.5,
          gap: 2,
          flexWrap: "wrap",
          alignItems: "flex-end",
          justifyContent: "space-between",
        }}
      >
        <Box sx={{ minWidth: 0 }}>
          <Typography variant="h4" component="h1" gutterBottom>
            {t("title")}
          </Typography>
          <Typography color="text.secondary">{t("intro")}</Typography>
        </Box>
        <Button variant="contained" startIcon={<Add />} onClick={() => setCreating(true)}>
          {t("newCompany")}
        </Button>
      </Stack>
      {companies.data === undefined ? (
        companies.error === null ? (
          <Loading />
        ) : (
          <LoadFailure
            failure={failureFromError(companies.error)}
            onRetry={() => void companies.refetch()}
          />
        )
      ) : companies.data.length === 0 ? (
        <Typography>{t("empty")}</Typography>
      ) : (
        <TableContainer component={Paper} variant="outlined">
          <Table aria-label={t("title")}>
            <TableHead>
              <TableRow>
                <TableCell>{t("name")}</TableCell>
                <TableCell>{t("code")}</TableCell>
                <TableCell>{t("timeZone")}</TableCell>
                <TableCell>{t("status")}</TableCell>
                <TableCell align="right">{t("actions")}</TableCell>
              </TableRow>
            </TableHead>
            <TableBody>
              {companies.data.map((company) => {
                const active = company.status === "Active";
                return (
                  <TableRow key={company.id}>
                    <TableCell component="th" scope="row">
                      {company.name}
                    </TableCell>
                    <TableCell>{company.code}</TableCell>
                    <TableCell>{company.timeZoneId}</TableCell>
                    <TableCell>
                      <Chip
                        size="small"
                        variant="outlined"
                        color={active ? "success" : "default"}
                        icon={active ? <CheckCircleOutline /> : <Block />}
                        label={active ? t("active") : t("suspended")}
                      />
                    </TableCell>
                    <TableCell align="right">
                      <Stack
                        direction="row"
                        sx={{ gap: 1, justifyContent: "flex-end", flexWrap: "wrap" }}
                      >
                        <Button
                          size="small"
                          aria-label={`${t("inviteAdmin")}: ${company.name}`}
                          onClick={() => setInviting(company)}
                        >
                          {t("inviteAdmin")}
                        </Button>
                        <Button
                          size="small"
                          color={active ? "error" : "primary"}
                          aria-label={`${active ? t("suspend") : t("resume")}: ${company.name}`}
                          onClick={() => setChanging(company)}
                        >
                          {active ? t("suspend") : t("resume")}
                        </Button>
                      </Stack>
                    </TableCell>
                  </TableRow>
                );
              })}
            </TableBody>
          </Table>
        </TableContainer>
      )}
      {creating && (
        <NewCompanyDialog
          onClose={() => setCreating(false)}
          onCreated={() => {
            setCreating(false);
            reload();
          }}
        />
      )}
      {inviting !== undefined && (
        <InviteAdminDialog company={inviting} onClose={() => setInviting(undefined)} />
      )}
      {changing !== undefined && (
        <StatusDialog
          company={changing}
          onClose={() => setChanging(undefined)}
          onChanged={() => {
            setChanging(undefined);
            reload();
          }}
        />
      )}
    </Container>
  );
}
