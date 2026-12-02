import Add from "@mui/icons-material/Add";
import Block from "@mui/icons-material/Block";
import CheckCircleOutline from "@mui/icons-material/CheckCircleOutlined";
import Box from "@mui/material/Box";
import Button from "@mui/material/Button";
import Chip from "@mui/material/Chip";
import Container from "@mui/material/Container";
import Paper from "@mui/material/Paper";
import Stack from "@mui/material/Stack";
import type { Theme } from "@mui/material/styles";
import Table from "@mui/material/Table";
import TableBody from "@mui/material/TableBody";
import TableCell from "@mui/material/TableCell";
import TableContainer from "@mui/material/TableContainer";
import TableHead from "@mui/material/TableHead";
import TableRow from "@mui/material/TableRow";
import Typography from "@mui/material/Typography";
import useMediaQuery from "@mui/material/useMediaQuery";
import { useQuery } from "@tanstack/react-query";
import { useState } from "react";
import { useTranslation } from "react-i18next";
import { FailureError, failureFromError, failureOf } from "../api/problems";
import { useServices } from "../app/services";
import { LoadFailure, Loading } from "../layout/LoadState";
import { InviteAdminDialog, NewCompanyDialog, StatusDialog, type Company } from "./CompanyDialogs";

export const companiesQueryKey = ["platform", "companies"] as const;

type CompanyActionsProps = {
  company: Company;
  inTable: boolean;
  onInvite: (company: Company) => void;
  onChangeStatus: (company: Company) => void;
};

export function CompaniesPage() {
  const { t } = useTranslation("platform");
  const { api, queryClient } = useServices();
  const wide = useMediaQuery((theme: Theme) => theme.breakpoints.up("md"), { noSsr: true });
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
  const actions = { onInvite: setInviting, onChangeStatus: setChanging };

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
      ) : wide ? (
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
              {companies.data.map((company) => (
                <TableRow key={company.id}>
                  <TableCell component="th" scope="row" sx={{ overflowWrap: "anywhere" }}>
                    {company.name}
                  </TableCell>
                  <TableCell sx={{ overflowWrap: "anywhere" }}>{company.code}</TableCell>
                  <TableCell>{company.timeZoneId}</TableCell>
                  <TableCell>
                    <StatusChip company={company} />
                  </TableCell>
                  <TableCell align="right">
                    <CompanyActions company={company} inTable {...actions} />
                  </TableCell>
                </TableRow>
              ))}
            </TableBody>
          </Table>
        </TableContainer>
      ) : (
        <Stack component="ul" aria-label={t("title")} spacing={1.5} sx={{ m: 0, p: 0 }}>
          {companies.data.map((company) => (
            <Paper
              component="li"
              variant="outlined"
              key={company.id}
              sx={{ p: 2, listStyle: "none" }}
            >
              <Stack
                direction="row"
                sx={{ gap: 1, alignItems: "flex-start", justifyContent: "space-between" }}
              >
                <Typography
                  variant="subtitle1"
                  component="h2"
                  sx={{ fontWeight: 500, overflowWrap: "anywhere" }}
                >
                  {company.name}
                </Typography>
                <StatusChip company={company} />
              </Stack>
              <Typography variant="body2" color="text.secondary" sx={{ overflowWrap: "anywhere" }}>
                {t("code")}: {company.code}
              </Typography>
              <Typography variant="body2" color="text.secondary" sx={{ mb: 1 }}>
                {t("timeZone")}: {company.timeZoneId}
              </Typography>
              <CompanyActions company={company} inTable={false} {...actions} />
            </Paper>
          ))}
        </Stack>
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

function StatusChip({ company }: { company: Company }) {
  const { t } = useTranslation("platform");
  const active = company.status === "Active";
  return (
    <Chip
      size="small"
      variant="outlined"
      color={active ? "success" : "default"}
      icon={active ? <CheckCircleOutline /> : <Block />}
      label={active ? t("active") : t("suspended")}
    />
  );
}

function CompanyActions({ company, inTable, onInvite, onChangeStatus }: CompanyActionsProps) {
  const { t } = useTranslation("platform");
  const active = company.status === "Active";
  return (
    <Stack
      direction="row"
      sx={{
        gap: 1,
        justifyContent: inTable ? "flex-end" : "flex-start",
        flexWrap: inTable ? "nowrap" : "wrap",
        whiteSpace: "nowrap",
      }}
    >
      <Button
        size="small"
        aria-label={`${t("inviteAdmin")}: ${company.name}`}
        onClick={() => onInvite(company)}
      >
        {t("inviteAdmin")}
      </Button>
      <Button
        size="small"
        color={active ? "error" : "primary"}
        aria-label={`${active ? t("suspend") : t("resume")}: ${company.name}`}
        onClick={() => onChangeStatus(company)}
      >
        {active ? t("suspend") : t("resume")}
      </Button>
    </Stack>
  );
}
