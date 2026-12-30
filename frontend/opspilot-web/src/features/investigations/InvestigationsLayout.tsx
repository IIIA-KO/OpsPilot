import { useQuery, useQueryClient } from "@tanstack/react-query";
import { useEffect, useState } from "react";
import { useLocation, useMatch } from "react-router";
import { ButtonLink } from "../../shared/components/Button";
import { Select } from "../../shared/components/Field";
import { ListItem, ListPane } from "../../shared/components/ListPane";
import { Pager, pageOf } from "../../shared/components/Pager";
import { QueryView } from "../../shared/components/QueryView";
import { Time } from "../../shared/components/Time";
import { usePanel } from "../../shared/usePanel";
import { keepSearch, useSearchParam } from "../../shared/useSearchParam";
import { useIncidentNames } from "../demo/api";
import { useWorkspace } from "../workspaces/workspace";
import {
  investigationQuery,
  investigationsQuery,
  resultQuery,
  resultsQuery,
} from "./api";
import { InvestigationStatusBadge, statusNames } from "./status";

const pageSize = 20;
const field =
  "min-h-9 w-full min-w-0 rounded-ui border border-field bg-panel px-2 py-1.5 text-[14px] text-ink pointer-coarse:min-h-11 pointer-coarse:text-base";

function Search() {
  const [search, setSearch] = useSearchParam("search");
  const [text, setText] = useState(search ?? "");
  useEffect(() => {
    if (text.trim() === (search ?? "")) {
      return;
    }

    const timer = setTimeout(() => {
      setSearch(text.trim(), ["page"]);
    }, 250);

    return () => {
      clearTimeout(timer);
    };
  }, [text, search, setSearch]);

  return (
    <input
      type="search"
      aria-label="Search by title"
      placeholder="Search by title"
      maxLength={200}
      value={text}
      onChange={(event) => {
        setText(event.target.value);
      }}
      className={field}
    />
  );
}

export interface ListPanel {
  listOpen: boolean;
  toggleList: () => void;
}

export function InvestigationsLayout() {
  const { id, path, canInvestigate, demo } = useWorkspace();
  const names = useIncidentNames(id, demo);
  const client = useQueryClient();
  const location = useLocation();
  const [search] = useSearchParam("search");
  const [status, setStatus] = useSearchParam("status");
  const [pageText, setPage] = useSearchParam("page");
  const page = pageOf(pageText);
  const knownStatus = status !== null && status in statusNames ? status : "";
  const filtered = search !== null || knownStatus !== "";
  const list = useQuery(
    investigationsQuery(id, {
      search: search ?? "",
      status: knownStatus,
      page,
      pageSize,
    }),
  );
  const root = `${path}/investigations`;
  const kept = keepSearch(location.search, ["search", "status", "page"]);
  const [listOpen, toggleList] = usePanel("investigations", true);
  const opened = useMatch("/workspaces/:workspaceId/investigations/:id/*")?.params.id;
  const canHide = opened !== undefined && opened !== "new";

  return (
    <ListPane
      title="Investigations"
      path={root}
      open={listOpen || !canHide}
      context={{ listOpen, toggleList } satisfies ListPanel}
      action={canInvestigate && <ButtonLink to={`${root}/new${kept}`}>New</ButtonLink>}
    >
      {names === undefined && (
        <div className="grid grid-cols-[minmax(0,1fr)_7rem] gap-2 border-b border-line px-3.5 py-2">
          <Search />
          <Select
            aria-label="Filter by status"
            value={knownStatus}
            onChange={(event) => {
              setStatus(event.target.value, ["page"]);
            }}
            className={field}
          >
            <option value="">All</option>
            {Object.entries(statusNames).map(([value, name]) => (
              <option key={value} value={value}>
                {name}
              </option>
            ))}
          </Select>
        </div>
      )}
      <QueryView query={list} loading="Loading investigations…">
        {({ items, totalCount }) => {
          return (
            <>
              {items.length === 0 ? (
                <p className="p-3.5 text-mute">
                  {filtered
                    ? "Nothing matches this filter."
                    : page > 1
                      ? "This page is empty."
                      : demo
                        ? "No investigations yet. Choose an incident on the Demo page."
                        : "No investigations yet."}
                </p>
              ) : (
                <ul className={list.isPlaceholderData ? "opacity-60" : ""}>
                  {items.map((item) => (
                    <ListItem
                      key={item.id}
                      to={`${root}/${item.id}${kept}`}
                      title={names?.get(item.id) ?? item.title}
                      onIntent={() => {
                        void client
                          .query(investigationQuery(id, item.id))
                          .catch(() => undefined);
                        if (item.status === "completed") {
                          void client
                            .query(resultsQuery(id, item.id))
                            .then(({ mainVersion }) =>
                              mainVersion === null
                                ? undefined
                                : client.query(resultQuery(id, item.id, mainVersion)),
                            )
                            .catch(() => undefined);
                        }
                      }}
                    >
                      <span>
                        <Time value={item.createdAt} />
                        {item.context && `, ${item.context.serviceName}`}
                      </span>
                      <InvestigationStatusBadge status={item.status} />
                    </ListItem>
                  ))}
                </ul>
              )}
              <Pager
                page={page}
                pageSize={pageSize}
                totalCount={totalCount}
                onChange={setPage}
              />
            </>
          );
        }}
      </QueryView>
    </ListPane>
  );
}
