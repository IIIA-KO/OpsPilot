import { useMutation, useQuery } from "@tanstack/react-query";
import { useState } from "react";
import { useNavigate, useParams } from "react-router";
import { messageOf } from "../../shared/api/errors";
import { BackLink } from "../../shared/components/BackLink";
import { Button } from "../../shared/components/Button";
import { ConfirmDialog } from "../../shared/components/ConfirmDialog";
import { ConnectionTestResult } from "../../shared/components/ConnectionTestResult";
import { Fact, Facts } from "../../shared/components/Facts";
import { Notice } from "../../shared/components/Notice";
import { QueryView } from "../../shared/components/QueryView";
import { Time } from "../../shared/components/Time";
import { usePageTitle } from "../../shared/usePageTitle";
import { useWorkspace } from "../workspaces/workspace";
import {
  integrationQuery,
  integrationsApi,
  integrationTestQuery,
  providerNames,
  type Integration,
} from "./api";
import { IntegrationForm } from "./IntegrationForm";
import { IntegrationStatusBadge } from "./IntegrationStatusBadge";
import { useIntegrationActions } from "./useIntegrationActions";

export function IntegrationPage() {
  usePageTitle("Data source");
  const { integrationId = "" } = useParams();
  const { id, path } = useWorkspace();
  const integration = useQuery(integrationQuery(id, integrationId));

  return (
    <div className="grid max-w-3xl gap-5 p-5">
      <BackLink to={`${path}/integrations`}>All integrations</BackLink>
      <QueryView query={integration} loading="Loading the data source…">
        {(data) => <Details key={data.id} integration={data} />}
      </QueryView>
    </div>
  );
}

function Details({ integration }: { integration: Integration }) {
  const { path } = useWorkspace();
  const { workspaceId, refresh, test, forget } = useIntegrationActions();
  const navigate = useNavigate();
  const [editing, setEditing] = useState(false);
  const [deleting, setDeleting] = useState(false);
  const lastTest = useQuery(integrationTestQuery(workspaceId, integration.id));
  const disabled = integration.status === "disabled";
  const provider = providerNames[integration.provider];

  const testing = useMutation({ mutationFn: () => test(integration.id) });
  const switching = useMutation({
    mutationFn: () =>
      disabled
        ? integrationsApi.enable(workspaceId, integration.id)
        : integrationsApi.disable(workspaceId, integration.id),
    onSuccess: async () => {
      forget(integration.id);
      await refresh();
    },
  });
  const removing = useMutation({
    mutationFn: () => integrationsApi.delete(workspaceId, integration.id),
    onSuccess: async () => {
      await navigate(`${path}/integrations`);
      await refresh();
    },
  });

  if (editing) {
    return (
      <>
        <h2 className="text-xl font-semibold">Edit {integration.name}</h2>
        <IntegrationForm
          integration={integration}
          onSubmit={async (request) => {
            await integrationsApi.update(workspaceId, integration.id, request);
            forget(integration.id);
            if (disabled) {
              await refresh();
            } else {
              await test(integration.id);
            }

            setEditing(false);
          }}
          onCancel={() => {
            setEditing(false);
          }}
        />
      </>
    );
  }

  const failure = testing.error ?? switching.error;
  const busy = testing.isPending || switching.isPending;

  return (
    <>
      <div className="flex flex-wrap items-center justify-between gap-x-5 gap-y-3">
        <div className="flex flex-wrap items-center gap-x-5 gap-y-1">
          <h2 className="text-xl font-semibold">{integration.name}</h2>
          <IntegrationStatusBadge status={integration.status} />
        </div>
        <div className="flex flex-wrap gap-2">
          <Button
            look="primary"
            busy={testing.isPending}
            disabled={disabled || busy}
            onClick={() => {
              switching.reset();
              testing.mutate();
            }}
          >
            Test connection
          </Button>
          <Button
            disabled={busy}
            onClick={() => {
              setEditing(true);
            }}
          >
            Edit
          </Button>
          <Button
            busy={switching.isPending}
            disabled={busy}
            onClick={() => {
              testing.reset();
              switching.mutate();
            }}
          >
            {disabled ? "Enable" : "Disable"}
          </Button>
          <Button
            look="danger"
            disabled={busy}
            onClick={() => {
              setDeleting(true);
            }}
          >
            Delete
          </Button>
        </div>
      </div>
      {failure ? (
        <Notice tone="bad">{messageOf(failure)}</Notice>
      ) : (
        <ConnectionTestResult test={lastTest.data} source={provider} />
      )}
      <Facts>
        <Fact name="Type">{provider}</Fact>
        <Fact name="Base URL">{integration.configuration.baseUrl}</Fact>
        <Fact name="Credentials">
          {integration.authenticationConfigured ? "Stored encrypted" : "None"}
        </Fact>
        <Fact name="Service label">{integration.configuration.serviceLabel}</Fact>
        <Fact name="Timeout">{integration.configuration.timeoutSeconds} seconds</Fact>
        <Fact name="Last successful test">
          {integration.lastValidatedAt === null ? (
            "Never"
          ) : (
            <Time value={integration.lastValidatedAt} />
          )}
        </Fact>
        <Fact name="Added">
          <Time value={integration.createdAt} />
        </Fact>
      </Facts>
      <ConfirmDialog
        open={deleting}
        title={`Delete ${integration.name}?`}
        confirmLabel="Delete data source"
        danger
        busy={removing.isPending}
        error={removing.isError ? messageOf(removing.error) : undefined}
        onConfirm={() => {
          removing.mutate();
        }}
        onClose={() => {
          removing.reset();
          setDeleting(false);
        }}
      >
        <p>
          The stored credentials are erased and new investigations cannot use it. Evidence
          that was already collected stays. This cannot be undone.
        </p>
      </ConfirmDialog>
    </>
  );
}
