import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import { Link, useNavigate } from "react-router";
import { messageOf } from "../../shared/api/errors";
import { Button } from "../../shared/components/Button";
import { ConfirmDialog } from "../../shared/components/ConfirmDialog";
import { Select } from "../../shared/components/Field";
import { Pager, pageOf } from "../../shared/components/Pager";
import { QueryView } from "../../shared/components/QueryView";
import { Time } from "../../shared/components/Time";
import { usePageTitle } from "../../shared/usePageTitle";
import { useSearchParam } from "../../shared/useSearchParam";
import { sessionKey, useAccount, type WorkspaceRole } from "../auth/session";
import {
  invitationsQuery,
  membersQuery,
  workspaceKeys,
  workspacesApi,
  type Member,
} from "./api";
import { InviteDialog } from "./InviteDialog";
import { roleNotes, rolesFor } from "./roles";
import { useWorkspace } from "./workspace";

const pageSize = 20;
const row =
  "grid items-center gap-x-4 gap-y-2 border-b border-line px-3.5 py-2.5 last:border-b-0 md:grid-cols-[minmax(0,1fr)_9rem_13rem_auto]";

type Change = { member: Member; role: WorkspaceRole } | { member: Member; role: null };

function ChangeDialog({ change, onClose }: { change: Change; onClose: () => void }) {
  const { id, name } = useWorkspace();
  const client = useQueryClient();
  const navigate = useNavigate();
  const { member, role } = change;
  const isSelf = member.userId === useAccount().id;
  const save = useMutation({
    mutationFn: async () => {
      if (role === null) {
        await workspacesApi.removeMember(id, member.userId);
      } else {
        await workspacesApi.changeRole(id, member.userId, role);
      }
    },
    onSuccess: async () => {
      if (isSelf) {
        // This page is not theirs any more, so it must not ask for its data again.
        await navigate(role === null ? "/" : `/workspaces/${id}`, { replace: true });
        await client.invalidateQueries({ queryKey: sessionKey });

        return;
      }

      onClose();
      await client.invalidateQueries({ queryKey: workspaceKeys.people(id) });
    },
  });
  const who = isSelf ? "you" : member.displayName;

  return (
    <ConfirmDialog
      open
      title={role === null ? `Remove ${who} from ${name}?` : `Make ${who} ${role}?`}
      confirmLabel={role === null ? "Remove" : "Change role"}
      danger={role === null}
      busy={save.isPending}
      error={save.isError ? messageOf(save.error) : undefined}
      onConfirm={() => {
        save.mutate();
      }}
      onClose={onClose}
    >
      {role === null ? (
        <p>
          {isSelf ? "You lose" : `${member.displayName} loses`} access at once. The
          account and everything it created stay.
        </p>
      ) : (
        <p>{roleNotes[role]}</p>
      )}
      {isSelf && role !== null && role !== "Owner" && (
        <p>You cannot undo this yourself. An owner has to give your role back.</p>
      )}
    </ConfirmDialog>
  );
}

function MemberRow({
  member,
  onChange,
}: {
  member: Member;
  onChange: (change: Change) => void;
}) {
  const { path, role: ownRole } = useWorkspace();
  const isSelf = member.userId === useAccount().id;
  const canChange = ownRole === "Owner" || member.role !== "Owner";

  return (
    <li className={row}>
      <div className="min-w-0">
        <p className="font-medium">
          {member.displayName}
          {isSelf && <span className="font-normal text-mute"> (you)</span>}
        </p>
        <p className="text-[14px] text-mute">
          {member.email}
          {!member.isActive && ", account disabled"}
        </p>
      </div>
      {canChange ? (
        <Select
          aria-label={`Role of ${member.displayName}`}
          value={member.role}
          onChange={(event) => {
            onChange({ member, role: event.target.value as WorkspaceRole });
          }}
          className="min-h-9 w-full rounded-ui border border-field bg-panel px-2 py-1.5 text-[14px] text-ink pointer-coarse:min-h-11 pointer-coarse:text-base"
        >
          {rolesFor(ownRole).map((role) => (
            <option key={role}>{role}</option>
          ))}
        </Select>
      ) : (
        <span className="px-2 text-[14px] max-md:px-0">{member.role}</span>
      )}
      <span className="text-[14px] text-mute">
        Joined <Time value={member.joinedAt} />
      </span>
      <span className="flex items-center justify-between gap-4 whitespace-nowrap md:w-40 md:justify-end">
        <Link
          to={`${path}/events?person=${member.userId}`}
          aria-label={`Events of ${member.displayName}`}
        >
          Events
        </Link>
        {canChange && (
          <Button
            look="danger"
            aria-label={`Remove ${member.displayName}`}
            onClick={() => {
              onChange({ member, role: null });
            }}
          >
            Remove
          </Button>
        )}
      </span>
    </li>
  );
}

function Invitations() {
  const { id } = useWorkspace();
  const client = useQueryClient();
  const invitations = useQuery(invitationsQuery(id));
  const [chosen, setChosen] = useState<{ id: string; email: string }>();
  const withdraw = useMutation({
    mutationFn: (invitationId: string) => workspacesApi.withdraw(id, invitationId),
    onSuccess: async () => {
      setChosen(undefined);
      await client.invalidateQueries({ queryKey: workspaceKeys.people(id) });
    },
  });

  return (
    <QueryView query={invitations} loading="Loading invitations…">
      {(items) =>
        items.length > 0 && (
          <section aria-labelledby="invitations-heading" className="grid gap-2">
            <h2 id="invitations-heading" className="text-lg font-semibold">
              Open invitations
            </h2>
            <ul className="border border-line bg-panel">
              {items.map((item) => (
                <li key={item.id} className={row}>
                  <div className="min-w-0">
                    <p className="font-medium">{item.email}</p>
                    <p className="text-[14px] text-mute">Invited by {item.invitedBy}</p>
                  </div>
                  <span className="text-[14px] md:px-2">{item.role}</span>
                  <span className="text-[14px] text-mute">
                    Until <Time value={item.expiresAt} />
                  </span>
                  <span className="flex justify-end md:w-40">
                    <Button
                      aria-label={`Withdraw the invitation for ${item.email}`}
                      onClick={() => {
                        setChosen(item);
                      }}
                    >
                      Withdraw
                    </Button>
                  </span>
                </li>
              ))}
            </ul>
            {chosen && (
              <ConfirmDialog
                open
                title="Withdraw this invitation?"
                confirmLabel="Withdraw"
                danger
                busy={withdraw.isPending}
                error={withdraw.isError ? messageOf(withdraw.error) : undefined}
                onConfirm={() => {
                  withdraw.mutate(chosen.id);
                }}
                onClose={() => {
                  setChosen(undefined);
                  withdraw.reset();
                }}
              >
                <p>The link that was sent to {chosen.email} stops working.</p>
              </ConfirmDialog>
            )}
          </section>
        )
      }
    </QueryView>
  );
}

export function PeoplePage() {
  usePageTitle("People");
  const { id } = useWorkspace();
  const [pageText, setPage] = useSearchParam("page");
  const page = pageOf(pageText);
  const members = useQuery(membersQuery(id, page, pageSize));
  const [change, setChange] = useState<Change>();

  return (
    <div className="grid max-w-5xl gap-6 p-5">
      <div className="flex flex-wrap items-center justify-between gap-3">
        <h1 className="text-xl font-semibold">People</h1>
        <InviteDialog />
      </div>
      <Invitations />
      <section aria-labelledby="members-heading" className="grid gap-2">
        <h2 id="members-heading" className="text-lg font-semibold">
          Members
        </h2>
        <QueryView query={members} loading="Loading people…">
          {({ items, totalCount }) => (
            <>
              {items.length === 0 ? (
                <p className="text-mute">This page is empty.</p>
              ) : (
                <ul
                  className={`border border-line bg-panel ${members.isPlaceholderData ? "opacity-60" : ""}`}
                >
                  {items.map((member) => (
                    <MemberRow key={member.userId} member={member} onChange={setChange} />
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
          )}
        </QueryView>
      </section>
      {change && (
        <ChangeDialog
          change={change}
          onClose={() => {
            setChange(undefined);
          }}
        />
      )}
    </div>
  );
}
