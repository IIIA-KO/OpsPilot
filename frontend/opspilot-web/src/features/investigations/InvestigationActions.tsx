import { LoaderCircle } from "lucide-react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import { messageOf } from "../../shared/api/errors";
import { Button } from "../../shared/components/Button";
import { ConfirmDialog } from "../../shared/components/ConfirmDialog";
import { SelectField } from "../../shared/components/Field";
import { Notice } from "../../shared/components/Notice";
import { labelOf, providersQuery, settingsQuery } from "../ai/api";
import { useWorkspace } from "../workspaces/workspace";
import { useAnalysisWatch } from "./AnalysisWatch";
import { investigationKeys, investigationsApi } from "./api";
import type { InvestigationData } from "./useInvestigationData";

function AnalyzeAgain({ data }: { data: InvestigationData }) {
  const { id: workspaceId } = useWorkspace();
  const client = useQueryClient();
  const watch = useAnalysisWatch();
  const [open, setOpen] = useState(false);
  const [chosen, setChosen] = useState<string>();
  const settings = useQuery(settingsQuery(workspaceId));
  const providers = useQuery(providersQuery(workspaceId));
  const usable = providers.data?.filter((item) => item.consented) ?? [];
  const { id, title } = data.investigation;
  const analyze = useMutation({
    mutationFn: (providerId: string) =>
      investigationsApi.analyze(workspaceId, id, providerId),
    onSuccess: async (run) => {
      watch({ id, title }, [run.id]);
      await client.invalidateQueries({
        queryKey: investigationKeys.one(workspaceId, id),
      });
      setOpen(false);
    },
  });
  const provider = usable.find((item) => item.id === chosen) ?? usable[0];
  if (settings.data?.analysisEnabled !== true || provider === undefined) {
    return null;
  }

  return (
    <>
      <Button
        disabled={data.analyzing.length > 0}
        onClick={() => {
          analyze.reset();
          setOpen(true);
        }}
      >
        {data.analyzing.length > 0 ? (
          <>
            <LoaderCircle
              size={18}
              aria-hidden="true"
              className="motion-safe:animate-spin"
            />
            Analyzing…
          </>
        ) : (
          "Analyze again"
        )}
      </Button>
      <ConfirmDialog
        open={open}
        title="Analyze the same evidence again"
        confirmLabel="Analyze"
        busy={analyze.isPending}
        error={analyze.isError ? messageOf(analyze.error) : undefined}
        onConfirm={() => {
          analyze.mutate(provider.id);
        }}
        onClose={() => {
          setOpen(false);
        }}
      >
        <p>
          The result becomes a new version next to the ones you have. The provider may
          charge for it.
        </p>
        <SelectField
          label="AI provider"
          value={provider.id}
          onChange={(event) => {
            setChosen(event.target.value);
          }}
        >
          {usable.map((item) => (
            <option key={item.id} value={item.id}>
              {labelOf(item)}
            </option>
          ))}
        </SelectField>
      </ConfirmDialog>
    </>
  );
}

export function InvestigationActions({ data }: { data: InvestigationData }) {
  const { id: workspaceId, canInvestigate } = useWorkspace();
  const client = useQueryClient();
  const { investigation, active, mayEdit } = data;
  const act = useMutation({
    mutationFn: (action: "cancel" | "retry") =>
      investigationsApi[action](workspaceId, investigation.id),
    onSettled: () =>
      client.invalidateQueries({ queryKey: investigationKeys.all(workspaceId) }),
  });

  return (
    <>
      <div className="flex flex-wrap gap-2 empty:hidden">
        {active && mayEdit && (
          <Button
            busy={act.isPending}
            disabled={investigation.cancellationRequested}
            onClick={() => {
              act.mutate("cancel");
            }}
          >
            {investigation.cancellationRequested ? "Cancelling…" : "Cancel"}
          </Button>
        )}
        {investigation.status === "failed" && canInvestigate && (
          <Button
            look="primary"
            busy={act.isPending}
            onClick={() => {
              act.mutate("retry");
            }}
          >
            Retry
          </Button>
        )}
        {investigation.status === "completed" && canInvestigate && (
          <AnalyzeAgain data={data} />
        )}
      </div>
      {act.isError && (
        <div className="basis-full">
          <Notice tone="bad">{messageOf(act.error)}</Notice>
        </div>
      )}
    </>
  );
}
