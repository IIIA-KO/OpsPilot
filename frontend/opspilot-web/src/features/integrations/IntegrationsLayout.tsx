import { useQuery } from "@tanstack/react-query";
import { ButtonLink } from "../../shared/components/Button";
import { ListItem, ListPane } from "../../shared/components/ListPane";
import { QueryView } from "../../shared/components/QueryView";
import { useWorkspace } from "../workspaces/workspace";
import { integrationsQuery, providerNames } from "./api";
import { IntegrationStatusBadge } from "./IntegrationStatusBadge";

export function IntegrationsLayout() {
  const { id, path, canManage, demo } = useWorkspace();
  const integrations = useQuery(integrationsQuery(id));
  const root = `${path}/integrations`;

  return (
    <ListPane
      title="Integrations"
      path={root}
      action={canManage && <ButtonLink to={`${root}/new`}>Add</ButtonLink>}
    >
      <QueryView query={integrations} loading="Loading integrations…">
        {(items) =>
          items.length === 0 ? (
            <p className="p-3.5 text-mute">
              No data sources yet.{" "}
              {!demo &&
                (canManage
                  ? "Add Prometheus for metrics or Loki for logs."
                  : "An owner or admin can add them.")}
            </p>
          ) : (
            <ul>
              {items.map((item) => (
                <ListItem
                  key={item.id}
                  to={canManage ? `${root}/${item.id}` : undefined}
                  title={item.name}
                >
                  {providerNames[item.provider]}
                  <IntegrationStatusBadge status={item.status} />
                </ListItem>
              ))}
            </ul>
          )
        }
      </QueryView>
    </ListPane>
  );
}
