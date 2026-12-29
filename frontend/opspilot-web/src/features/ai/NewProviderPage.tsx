import { useNavigate } from "react-router";
import { BackLink } from "../../shared/components/BackLink";
import { usePageTitle } from "../../shared/usePageTitle";
import { useWorkspace } from "../workspaces/workspace";
import { aiApi } from "./api";
import { ProviderForm } from "./ProviderForm";
import { useProviderActions } from "./useProviderActions";

export function NewProviderPage() {
  usePageTitle("Add an AI provider");
  const { path } = useWorkspace();
  const { workspaceId, test } = useProviderActions();
  const navigate = useNavigate();
  const root = `${path}/ai-settings`;

  return (
    <div className="grid gap-5 p-5">
      <BackLink to={root}>AI settings</BackLink>
      <h2 className="text-xl font-semibold">Add an AI provider</h2>
      <ProviderForm
        onSubmit={async (request, kind) => {
          const created = await aiApi.create(workspaceId, kind, request);
          await test(created.id);
          await navigate(`${root}/providers/${created.id}`);
        }}
        onCancel={() => {
          void navigate(root);
        }}
      />
    </div>
  );
}
