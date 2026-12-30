import { useQuery } from "@tanstack/react-query";
import { Link } from "react-router";
import { Button } from "../../shared/components/Button";
import { SelectField, TextField } from "../../shared/components/Field";
import { Pager, pageOf } from "../../shared/components/Pager";
import { QueryView } from "../../shared/components/QueryView";
import { dayOf, TimeOfDay } from "../../shared/components/Time";
import { usePageTitle } from "../../shared/usePageTitle";
import { useSearchParam } from "../../shared/useSearchParam";
import { eventsQuery, membersQuery, type AuditEvent } from "./api";
import { actorOf, categories, dayBoundary, describeEvent, linkOf } from "./events";
import { useWorkspace } from "./workspace";

const pageSize = 50;
const guid = /^[0-9a-f]{8}(-[0-9a-f]{4}){3}-[0-9a-f]{12}$/i;

function EventRow({ event }: { event: AuditEvent }) {
  const { path } = useWorkspace();
  const link = linkOf(event, path);

  return (
    <li className="grid gap-x-4 border-b border-line px-3.5 py-2 last:border-b-0 md:grid-cols-[5rem_minmax(0,1fr)_auto]">
      <span className="text-[14px] text-mute">
        <TimeOfDay value={event.createdAt} />
      </span>
      <span>
        <span className="font-medium">{actorOf(event)}</span> {describeEvent(event)}
        {event.outcome !== "Success" && (
          <span className="font-medium text-bad"> (did not work)</span>
        )}
      </span>
      {link !== undefined && (
        <Link to={link} aria-label={`Open ${event.resourceName ?? ""}`}>
          Open
        </Link>
      )}
    </li>
  );
}

export function EventsPage() {
  usePageTitle("Events");
  const { id } = useWorkspace();
  const [categoryText, setCategory] = useSearchParam("category");
  const [personText, setPerson] = useSearchParam("person");
  const [from, setFrom] = useSearchParam("from");
  const [to, setTo] = useSearchParam("to");
  const [pageText, setPage] = useSearchParam("page");
  const category =
    categoryText !== null && Object.hasOwn(categories, categoryText) ? categoryText : "";
  const person = personText !== null && guid.test(personText) ? personText : "";
  const page = pageOf(pageText);
  const people = useQuery(membersQuery(id, 1, 100)).data?.items ?? [];
  const events = useQuery(
    eventsQuery(id, {
      category,
      personId: person,
      from: dayBoundary(from, "start"),
      to: dayBoundary(to, "end"),
      page,
      pageSize,
    }),
  );
  const filtered = category !== "" || person !== "" || from !== null || to !== null;

  return (
    <div className="grid max-w-5xl gap-5 p-5">
      <div>
        <h1 className="text-xl font-semibold">Events</h1>
        <p className="text-mute">
          Who changed what in this workspace. Sign-ins belong to an account, not to a
          workspace, so they are not listed here.
        </p>
      </div>
      <div className="grid items-end gap-3 sm:grid-cols-2 lg:grid-cols-[1fr_1fr_10rem_10rem_auto]">
        <SelectField
          label="About"
          value={category}
          onChange={(event) => {
            setCategory(event.target.value, ["page"]);
          }}
        >
          <option value="">Everything</option>
          {Object.entries(categories).map(([value, name]) => (
            <option key={value} value={value}>
              {name}
            </option>
          ))}
        </SelectField>
        <SelectField
          label="Person"
          value={person}
          onChange={(event) => {
            setPerson(event.target.value, ["page"]);
          }}
        >
          <option value="">Everyone</option>
          {people.map(({ userId, displayName }) => (
            <option key={userId} value={userId}>
              {displayName}
            </option>
          ))}
          {person !== "" && !people.some(({ userId }) => userId === person) && (
            <option value={person}>Another person</option>
          )}
        </SelectField>
        <TextField
          label="From"
          type="date"
          value={from ?? ""}
          max={to ?? undefined}
          onChange={(event) => {
            setFrom(event.target.value, ["page"]);
          }}
        />
        <TextField
          label="To"
          type="date"
          value={to ?? ""}
          min={from ?? undefined}
          onChange={(event) => {
            setTo(event.target.value, ["page"]);
          }}
        />
        {filtered && (
          <div>
            <Button
              onClick={() => {
                setPage(null, ["category", "person", "from", "to"]);
              }}
            >
              Clear
            </Button>
          </div>
        )}
      </div>
      <QueryView query={events} loading="Loading events…">
        {({ items, totalCount }) => (
          <div>
            {items.length === 0 ? (
              <p className="text-mute">
                {filtered
                  ? "Nothing matches this filter."
                  : page > 1
                    ? "This page is empty."
                    : "Nothing has happened here yet."}
              </p>
            ) : (
              <ol
                aria-label="Events"
                className={`grid gap-5 ${events.isPlaceholderData ? "opacity-60" : ""}`}
              >
                {[...new Set(items.map(({ createdAt }) => dayOf(createdAt)))].map(
                  (day) => (
                    <li key={day} className="grid gap-2">
                      <h2 className="font-semibold">{day}</h2>
                      <ol className="border border-line bg-panel">
                        {items
                          .filter(({ createdAt }) => dayOf(createdAt) === day)
                          .map((event) => (
                            <EventRow key={event.id} event={event} />
                          ))}
                      </ol>
                    </li>
                  ),
                )}
              </ol>
            )}
            <Pager
              page={page}
              pageSize={pageSize}
              totalCount={totalCount}
              onChange={setPage}
            />
          </div>
        )}
      </QueryView>
    </div>
  );
}
