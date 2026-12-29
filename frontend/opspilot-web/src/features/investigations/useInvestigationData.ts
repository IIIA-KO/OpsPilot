import { useQuery, useQueryClient } from "@tanstack/react-query";
import { useEffect, useRef, useState } from "react";
import { useOutletContext } from "react-router";
import { useAnalysisWatch } from "./AnalysisWatch";
import {
  collectionsQuery,
  evidenceQuery,
  evidenceRequestsQuery,
  investigationKeys,
  isActive,
  resultQuery,
  resultsQuery,
  runsQuery,
  sentToAIQuery,
  type Investigation,
} from "./api";

export function useInvestigationData(
  workspaceId: string,
  investigation: Investigation,
  chosenVersion: number | undefined,
) {
  const client = useQueryClient();
  const { id, status } = investigation;
  const active = isActive(status);
  const live = { refetchInterval: active ? 2_000 : (false as const) };
  const collections = useQuery({ ...collectionsQuery(workspaceId, id), ...live });
  const requests = useQuery({ ...evidenceRequestsQuery(workspaceId, id), ...live });
  const sent = useQuery({ ...sentToAIQuery(workspaceId, id), ...live });
  const runs = useQuery(runsQuery(workspaceId, id));
  const results = useQuery({ ...resultsQuery(workspaceId, id), enabled: !active });

  const itemCount = [
    ...(collections.data?.items ?? []),
    ...(requests.data?.items ?? []),
  ].reduce((sum, item) => sum + item.itemCount, 0);
  const evidence = useQuery({
    ...evidenceQuery(workspaceId, id, itemCount),
    enabled: !collections.isPending && !requests.isPending,
  });

  const items = results.data?.items ?? [];
  const version =
    items.find((item) => item.version === chosenVersion)?.version ??
    results.data?.mainVersion ??
    undefined;
  const result = useQuery(resultQuery(workspaceId, id, version));

  useEffect(() => {
    void client.invalidateQueries({ queryKey: investigationKeys.lists(workspaceId) });
  }, [client, workspaceId, status]);

  const [watched] = useState(active);
  // The progress stays until the report can take its place, so that the page does not collapse between them.
  const opening =
    watched &&
    status === "completed" &&
    (results.isPending || (version !== undefined && result.isPending));

  const wasActive = useRef(active);
  useEffect(() => {
    const ended = wasActive.current && !active;
    wasActive.current = active;
    if (ended) {
      void client.invalidateQueries({ queryKey: investigationKeys.one(workspaceId, id) });
    }
  }, [client, workspaceId, id, active]);

  const watch = useAnalysisWatch();
  const analyzing = runs.data?.items.filter((run) => run.status === "pending") ?? [];
  const analyzingIds = analyzing.map((run) => run.id).join(" ");
  useEffect(() => {
    if (analyzingIds !== "") {
      watch({ id, title: investigation.title }, analyzingIds.split(" "));
    }
  }, [watch, id, investigation.title, analyzingIds]);
  const [analyzedAgain, setAnalyzedAgain] = useState(false);
  if (analyzingIds !== "" && !analyzedAgain) {
    setAnalyzedAgain(true);
  }

  return {
    investigation,
    analyzing,
    analyzedAgain,
    active,
    watched,
    opening,
    collections,
    requests,
    sent,
    runs,
    results,
    result,
    evidence,
    summary: items.find((item) => item.version === result.data?.version),
  };
}

export type InvestigationData = ReturnType<typeof useInvestigationData> & {
  mayEdit: boolean;
};

export const useInvestigationPage = () => useOutletContext<InvestigationData>();
