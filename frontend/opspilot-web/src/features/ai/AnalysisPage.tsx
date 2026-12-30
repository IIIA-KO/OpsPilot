import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { messageOf } from "../../shared/api/errors";
import { BackLink } from "../../shared/components/BackLink";
import { SelectField } from "../../shared/components/Field";
import { Notice } from "../../shared/components/Notice";
import { QueryView } from "../../shared/components/QueryView";
import { SwitchField } from "../../shared/components/SwitchField";
import { usePageTitle } from "../../shared/usePageTitle";
import { useRecordings } from "../demo/api";
import { useWorkspace } from "../workspaces/workspace";
import {
  aiApi,
  aiKeys,
  providersQuery,
  settingsQuery,
  type AISettings,
  type ProviderSummary,
  labelOf,
} from "./api";

export function AnalysisPage() {
  usePageTitle("AI analysis");
  const { id, path } = useWorkspace();
  const settings = useQuery(settingsQuery(id));
  const providers = useQuery(providersQuery(id));

  return (
    <div className="grid max-w-2xl gap-5 p-5">
      <BackLink to={`${path}/ai-settings`}>AI settings</BackLink>
      <h2 className="text-xl font-semibold">Analysis</h2>
      <QueryView query={settings} loading="Loading the settings…">
        {(current) => (
          <QueryView query={providers} loading="Loading the settings…">
            {(items) => <Form settings={current} providers={items} />}
          </QueryView>
        )}
      </QueryView>
    </div>
  );
}

interface FormProps {
  settings: AISettings;
  providers: ProviderSummary[];
}

function missingFor({ defaultProviderId }: AISettings, providers: ProviderSummary[]) {
  if (providers.length === 0) {
    return "Add an AI provider. Until then investigations only collect evidence.";
  }

  const chosen = providers.find((provider) => provider.id === defaultProviderId);
  if (!chosen) {
    return "Choose the provider for the analysis below.";
  }

  return chosen.consented
    ? undefined
    : `${chosen.name} may not receive evidence yet. Allow it on the page of the provider.`;
}

function Form({ settings, providers }: FormProps) {
  const client = useQueryClient();
  const { id, canManage, demo } = useWorkspace();
  const recorded = useRecordings(id, demo) !== undefined;
  const change = useMutation({
    mutationFn: (values: Partial<AISettings>) => aiApi.changeSettings(id, values),
    onSuccess: (saved) => {
      client.setQueryData(aiKeys.settings(id), saved);
    },
  });
  const locked = !canManage || change.isPending;
  const missing = missingFor(settings, providers);

  return (
    <div className="grid gap-5">
      {!canManage && (
        <Notice tone="info">
          {demo
            ? recorded
              ? "This demo shows recordings, so no AI is connected. In your own installation you choose the AI here."
              : "The demo only reads. These settings cannot be changed."
            : "Only an owner or admin can change these settings."}
        </Notice>
      )}
      {change.isError && <Notice tone="bad">{messageOf(change.error)}</Notice>}
      {!demo && settings.analysisEnabled && missing !== undefined && (
        <Notice tone="warn">{missing}</Notice>
      )}
      <SwitchField
        label="Analyze investigations with AI"
        hint="The AI writes a report with likely causes, and every claim names its evidence. Secrets are removed before anything is sent."
        checked={settings.analysisEnabled}
        disabled={locked}
        onChange={(analysisEnabled) => {
          change.mutate({ analysisEnabled });
        }}
      />
      <SelectField
        label="Provider for the analysis"
        value={settings.defaultProviderId ?? ""}
        disabled={locked || providers.length === 0}
        onChange={(event) => {
          change.mutate({ defaultProviderId: event.target.value });
        }}
      >
        {settings.defaultProviderId === null && (
          <option value="" disabled>
            {providers.length === 0 ? "No provider yet" : "Choose a provider"}
          </option>
        )}
        {providers.map((provider) => (
          <option key={provider.id} value={provider.id}>
            {labelOf(provider)}
          </option>
        ))}
      </SelectField>
      <SwitchField
        label="Let the AI ask for more evidence"
        hint="The AI may ask for further metrics and logs from a fixed list. OpsPilot checks every request, and only reads. This uses more tokens."
        checked={settings.evidenceRequestsEnabled}
        disabled={locked}
        onChange={(evidenceRequestsEnabled) => {
          change.mutate({ evidenceRequestsEnabled });
        }}
      />
      <p role="status" className="min-h-6 text-mute">
        {change.isPending ? "Saving…" : change.isSuccess ? "Saved." : ""}
      </p>
    </div>
  );
}
