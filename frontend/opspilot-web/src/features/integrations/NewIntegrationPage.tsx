import { useNavigate } from "react-router";
import { BackLink } from "../../shared/components/BackLink";
import { usePageTitle } from "../../shared/usePageTitle";
import { useWorkspace } from "../workspaces/workspace";
import { integrationsApi } from "./api";
import { IntegrationForm } from "./IntegrationForm";
import { useIntegrationActions } from "./useIntegrationActions";

export function NewIntegrationPage() {
  usePageTitle("Add a data source");
  const { path } = useWorkspace();
  const { workspaceId, test } = useIntegrationActions();
  const navigate = useNavigate();
  const root = `${path}/integrations`;

  return (
    <div className="grid gap-5 p-5">
      <BackLink to={root}>All integrations</BackLink>
      <h2 className="text-xl font-semibold">Add a data source</h2>
      <IntegrationForm
        onSubmit={async (request, provider) => {
          const created = await integrationsApi.create(workspaceId, provider, request);
          await test(created.id);
          await navigate(`${root}/${created.id}`);
        }}
        onCancel={() => {
          void navigate(root);
        }}
      />
    </div>
  );
}
