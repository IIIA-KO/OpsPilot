import { useQuery } from "@tanstack/react-query";
import { ButtonLink } from "../../shared/components/Button";
import { ListItem, ListPane } from "../../shared/components/ListPane";
import { QueryView } from "../../shared/components/QueryView";
import { useWorkspace } from "../workspaces/workspace";
import { providersQuery } from "./api";

export function AILayout() {
  const { id, path, canManage } = useWorkspace();
  const providers = useQuery(providersQuery(id));
  const root = `${path}/ai-settings`;

  return (
    <ListPane
      title="AI settings"
      path={root}
      action={
        canManage && <ButtonLink to={`${root}/providers/new`}>Add provider</ButtonLink>
      }
    >
      <ul>
        <ListItem to={`${root}/analysis`} title="Analysis">
          What the AI may do
        </ListItem>
      </ul>
      <h2 className="px-3.5 pt-4 pb-1.5 text-[13px] font-medium text-mute">Providers</h2>
      <QueryView query={providers} loading="Loading providers…">
        {(items) =>
          items.length === 0 ? (
            <p className="px-3.5 pb-3.5 text-mute">No AI provider yet.</p>
          ) : (
            <ul className="border-t border-line">
              {items.map((item) => (
                <ListItem
                  key={item.id}
                  to={canManage ? `${root}/providers/${item.id}` : undefined}
                  title={item.name}
                >
                  {item.model}
                </ListItem>
              ))}
            </ul>
          )
        }
      </QueryView>
    </ListPane>
  );
}
