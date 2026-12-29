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
  aiApi,
  kindNames,
  providerQuery,
  providerTestQuery,
  settingsQuery,
  type AISettings,
  type Provider,
} from "./api";
import { ProviderForm } from "./ProviderForm";
import { useProviderActions } from "./useProviderActions";

export function ProviderPage() {
  usePageTitle("AI provider");
  const { providerId = "" } = useParams();
  const { id, path } = useWorkspace();
  const provider = useQuery(providerQuery(id, providerId));
  const settings = useQuery(settingsQuery(id));

  return (
    <div className="grid max-w-3xl gap-5 p-5">
      <BackLink to={`${path}/ai-settings`}>AI settings</BackLink>
      <QueryView query={provider} loading="Loading the provider…">
        {(data) => (
          <QueryView query={settings} loading="Loading the provider…">
            {(current) => <Details key={data.id} provider={data} settings={current} />}
          </QueryView>
        )}
      </QueryView>
    </div>
  );
}

interface DetailsProps {
  provider: Provider;
  settings: AISettings;
}

function Details({ provider, settings }: DetailsProps) {
  const { path } = useWorkspace();
  const { workspaceId, refresh, test, forget } = useProviderActions();
  const navigate = useNavigate();
  const [mode, setMode] = useState<"view" | "edit" | "allow" | "delete">("view");
  const lastTest = useQuery(providerTestQuery(workspaceId, provider.id));
  const inUse = settings.analysisEnabled && settings.defaultProviderId === provider.id;
  const close = () => {
    setMode("view");
  };

  const testing = useMutation({ mutationFn: () => test(provider.id) });
  const choosing = useMutation({
    mutationFn: () =>
      aiApi.changeSettings(workspaceId, {
        analysisEnabled: true,
        defaultProviderId: provider.id,
      }),
    onSuccess: refresh,
  });
  const allowing = useMutation({
    mutationFn: () => aiApi.allow(workspaceId, provider.id, provider.baseUrl),
    onSuccess: async () => {
      await refresh();
      close();
    },
    onError: refresh,
  });
  const withdrawing = useMutation({
    mutationFn: () => aiApi.withdraw(workspaceId, provider.id),
    onSuccess: refresh,
  });
  const removing = useMutation({
    mutationFn: () => aiApi.delete(workspaceId, provider.id),
    onSuccess: async () => {
      await navigate(`${path}/ai-settings`);
      await refresh();
    },
  });

  if (mode === "edit") {
    return (
      <>
        <h2 className="text-xl font-semibold">Edit {provider.name}</h2>
        <ProviderForm
          provider={provider}
          onSubmit={async (request) => {
            await aiApi.update(workspaceId, provider.id, request);
            forget(provider.id);
            await test(provider.id);
            close();
          }}
          onCancel={close}
        />
      </>
    );
  }

  const actions = [testing, choosing, withdrawing];
  const busy = actions.some((action) => action.isPending);
  const failure = actions.find((action) => action.isError)?.error;
  const run = (action: { mutate: () => void }) => () => {
    actions.forEach((item) => {
      item.reset();
    });
    action.mutate();
  };

  return (
    <>
      <div className="flex flex-wrap items-center justify-between gap-x-5 gap-y-3">
        <h2 className="text-xl font-semibold">{provider.name}</h2>
        <div className="flex flex-wrap gap-2">
          <Button busy={testing.isPending} disabled={busy} onClick={run(testing)}>
            Test connection
          </Button>
          <Button
            disabled={busy}
            onClick={() => {
              setMode("edit");
            }}
          >
            Edit
          </Button>
          <Button
            look="danger"
            disabled={busy}
            onClick={() => {
              setMode("delete");
            }}
          >
            Delete
          </Button>
        </div>
      </div>
      {failure ? (
        <Notice tone="bad">{messageOf(failure)}</Notice>
      ) : (
        <ConnectionTestResult test={lastTest.data} source={provider.model} />
      )}
      <section
        aria-labelledby="permission-heading"
        className="grid justify-items-start gap-3 border border-line bg-panel p-4"
      >
        <h3 id="permission-heading" className="font-semibold">
          {provider.consentedAt === null
            ? "This provider gets no evidence yet"
            : inUse
              ? "Used for the analysis"
              : "Allowed to receive evidence"}
        </h3>
        {provider.consentedAt === null ? (
          <>
            <p>
              An analysis sends metrics and log lines of the investigation to{" "}
              <strong className="font-medium">{provider.baseUrl}</strong>. You decide
              whether that is allowed.
            </p>
            <Button
              look="primary"
              disabled={busy}
              onClick={() => {
                setMode("allow");
              }}
            >
              Allow evidence…
            </Button>
          </>
        ) : (
          <>
            <p>
              Allowed since <Time value={provider.consentedAt} /> for{" "}
              <strong className="font-medium">{provider.baseUrl}</strong>.
            </p>
            <div className="flex flex-wrap gap-2">
              {!inUse && (
                <Button
                  look="primary"
                  busy={choosing.isPending}
                  disabled={busy}
                  onClick={run(choosing)}
                >
                  Use for the analysis
                </Button>
              )}
              <Button
                busy={withdrawing.isPending}
                disabled={busy}
                onClick={run(withdrawing)}
              >
                Stop sending evidence
              </Button>
            </div>
          </>
        )}
      </section>
      <Facts>
        <Fact name="Type">{kindNames[provider.provider]}</Fact>
        <Fact name="Model">{provider.model}</Fact>
        <Fact name="API key">
          {provider.apiKeyConfigured ? "Stored encrypted" : "None"}
        </Fact>
        <Fact name="Limits">
          {provider.maximumInputTokens.toLocaleString()} tokens sent,{" "}
          {provider.maximumOutputTokens.toLocaleString()} received,{" "}
          {provider.timeoutSeconds} seconds
        </Fact>
        <Fact name="Last test">
          {provider.lastValidatedAt === null ? (
            "No successful test of these settings"
          ) : (
            <>
              Worked on <Time value={provider.lastValidatedAt} />
            </>
          )}
        </Fact>
      </Facts>
      <ConfirmDialog
        open={mode === "allow"}
        title={`Send evidence to ${provider.name}?`}
        confirmLabel="Allow evidence"
        busy={allowing.isPending}
        error={allowing.isError ? messageOf(allowing.error) : undefined}
        onConfirm={() => {
          allowing.mutate();
        }}
        onClose={() => {
          allowing.reset();
          close();
        }}
      >
        <p>
          Metrics, log lines and the text of an investigation go to{" "}
          <strong className="font-medium">{provider.baseUrl}</strong>. OpsPilot removes
          known secrets first, but log lines can still hold names, addresses or other
          private data.
        </p>
        <p>
          You can stop this at any time. Data that was already sent cannot be taken back.
        </p>
      </ConfirmDialog>
      <ConfirmDialog
        open={mode === "delete"}
        title={`Delete ${provider.name}?`}
        confirmLabel="Delete provider"
        danger
        busy={removing.isPending}
        error={removing.isError ? messageOf(removing.error) : undefined}
        onConfirm={() => {
          removing.mutate();
        }}
        onClose={() => {
          removing.reset();
          close();
        }}
      >
        <p>
          The stored key is erased
          {inUse ? " and AI analysis stops until you choose another provider" : ""}.
          Reports that it wrote stay. This cannot be undone.
        </p>
      </ConfirmDialog>
    </>
  );
}
