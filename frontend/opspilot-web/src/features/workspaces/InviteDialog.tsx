import { Dialog } from "@base-ui/react/dialog";
import { zodResolver } from "@hookform/resolvers/zod";
import { useMutation, useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import { useForm, useWatch } from "react-hook-form";
import { z } from "zod";
import { showServerErrors } from "../../shared/api/formErrors";
import { Button } from "../../shared/components/Button";
import { SelectField, TextField } from "../../shared/components/Field";
import { Notice } from "../../shared/components/Notice";
import { Time } from "../../shared/components/Time";
import { workspaceKeys, workspacesApi, type IssuedInvitation } from "./api";
import { invitedRoles, roleNotes } from "./roles";
import { useWorkspace } from "./workspace";

const schema = z.object({
  email: z.email("Enter an email address.").max(320),
  role: z.enum(invitedRoles),
});

function InviteLink({ invitation, code }: IssuedInvitation) {
  const [copied, setCopied] = useState<boolean>();
  // After the # it never reaches the log of a server or proxy.
  const link = `${location.origin}/invite#${code}`;

  return (
    <div className="grid gap-4">
      <p>
        Send this link to <strong className="font-medium">{invitation.email}</strong>. It
        works once, until <Time value={invitation.expiresAt} />. Anyone who has it can use
        it, so send it privately.
      </p>
      <TextField
        label="Invitation link"
        readOnly
        value={link}
        hint="Shown only now. If it gets lost, invite the same address again."
        onFocus={(event) => {
          event.target.select();
        }}
      />
      {copied === false && (
        <Notice tone="warn">
          This browser does not allow copying here. Select the link and copy it yourself.
        </Notice>
      )}
      <div className="flex flex-wrap justify-end gap-2">
        <Dialog.Close render={<Button>Close</Button>} />
        <Button
          look="primary"
          onClick={() => {
            // Browsers offer the clipboard only over HTTPS and on localhost.
            const clipboard = navigator.clipboard as Clipboard | undefined;
            void (clipboard?.writeText(link) ?? Promise.reject(new Error())).then(
              () => {
                setCopied(true);
              },
              () => {
                setCopied(false);
              },
            );
          }}
        >
          {copied === true ? "Copied" : "Copy link"}
        </Button>
      </div>
    </div>
  );
}

function InviteForm({ onInvited }: { onInvited: (issued: IssuedInvitation) => void }) {
  const { id } = useWorkspace();
  const client = useQueryClient();
  const form = useForm({
    resolver: zodResolver(schema),
    defaultValues: { email: "", role: "Member" as const },
  });
  const role = useWatch({ control: form.control, name: "role" });
  const invite = useMutation({
    mutationFn: (values: z.infer<typeof schema>) => workspacesApi.invite(id, values),
    onSuccess: (issued) => {
      onInvited(issued);
      void client.invalidateQueries({ queryKey: workspaceKeys.people(id) });
    },
    onError: (error) => {
      showServerErrors(error, form.setError, {
        "Invitations.InvalidEmail": "email",
        "Workspaces.AlreadyMember": "email",
        "Invitations.OwnerRole": "role",
      });
    },
  });
  const { errors } = form.formState;

  return (
    <form
      noValidate
      className="grid gap-4"
      onSubmit={(event) => {
        void form.handleSubmit((values) => {
          invite.mutate(values);
        })(event);
      }}
    >
      {errors.root?.server?.message !== undefined && (
        <Notice tone="bad">{errors.root.server.message}</Notice>
      )}
      <TextField
        label="Email"
        type="email"
        autoComplete="off"
        error={errors.email?.message}
        {...form.register("email")}
      />
      <SelectField
        label="Role"
        hint={roleNotes[role]}
        error={errors.role?.message}
        {...form.register("role")}
      >
        {invitedRoles.map((name) => (
          <option key={name}>{name}</option>
        ))}
      </SelectField>
      <div className="flex flex-wrap justify-end gap-2">
        <Dialog.Close render={<Button>Cancel</Button>} />
        <Button type="submit" look="primary" busy={invite.isPending}>
          Create the link
        </Button>
      </div>
    </form>
  );
}

export function InviteDialog() {
  const [open, setOpen] = useState(false);
  const [issued, setIssued] = useState<IssuedInvitation>();

  return (
    <Dialog.Root
      open={open}
      onOpenChange={(next) => {
        setOpen(next);
        setIssued(undefined);
      }}
    >
      <Dialog.Trigger render={<Button look="primary">Invite a person</Button>} />
      <Dialog.Portal>
        <Dialog.Backdrop className="fixed inset-0 z-20 bg-black/50" />
        <Dialog.Popup className="fixed top-1/2 left-1/2 z-30 grid max-h-[90dvh] w-[min(30rem,calc(100vw-2rem))] -translate-x-1/2 -translate-y-1/2 gap-4 overflow-y-auto rounded-ui border border-line bg-panel p-5 text-ink">
          <Dialog.Title className="text-lg font-semibold">
            {issued ? "The invitation is ready" : "Invite a person"}
          </Dialog.Title>
          {issued ? <InviteLink {...issued} /> : <InviteForm onInvited={setIssued} />}
        </Dialog.Popup>
      </Dialog.Portal>
    </Dialog.Root>
  );
}
