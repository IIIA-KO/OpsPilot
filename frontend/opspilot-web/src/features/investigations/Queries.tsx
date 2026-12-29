import { useQuery } from "@tanstack/react-query";
import { Status } from "../../shared/components/Status";
import { integrationsQuery } from "../integrations/api";
import { useWorkspace } from "../workspaces/workspace";
import type { EvidenceCollection } from "./api";
import { count, signalNames } from "./format";

export function Queries({
  items,
  open = false,
}: {
  items: EvidenceCollection[];
  open?: boolean;
}) {
  const { id } = useWorkspace();
  const integrations = useQuery(integrationsQuery(id));
  const failed = items.filter((item) => item.outcome === "failed").length;

  return (
    <details open={open || failed > 0} className="border border-line bg-panel">
      <summary className="px-3.5 py-2.5 font-medium">
        {count(items.length, "query", "queries")} to your systems
        {failed > 0 && <span className="text-bad">, {failed} failed</span>}
      </summary>
      <div className="overflow-x-auto">
        <table className="w-full text-left text-[14px]">
          <tbody>
            {items.map((item) => (
              <tr
                key={`${item.integrationId}${item.signal}`}
                className="border-t border-line align-top"
              >
                <td className="px-3.5 py-2">{signalNames[item.signal]}</td>
                <td className="px-3.5 py-2 text-mute">
                  {integrations.data?.find(({ id: key }) => key === item.integrationId)
                    ?.name ?? item.source}
                </td>
                <td className="px-3.5 py-2">
                  <Status
                    shape={
                      item.outcome === "collected"
                        ? "done"
                        : item.outcome === "failed"
                          ? "failed"
                          : "off"
                    }
                  >
                    {item.outcome === "collected"
                      ? count(item.itemCount, "item")
                      : item.outcome === "failed"
                        ? "Failed"
                        : "No data"}
                  </Status>
                  <span className="block text-[13px] text-mute">
                    {[
                      item.error?.message,
                      item.isTruncated && "There was more than the limit allows.",
                      item.withheldCount > 0 &&
                        `${count(item.withheldCount, "item")} held back because of possible secrets.`,
                    ]
                      .filter(Boolean)
                      .join(" ")}
                  </span>
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
    </details>
  );
}
