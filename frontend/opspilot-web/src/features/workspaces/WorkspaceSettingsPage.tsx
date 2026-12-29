import { zodResolver } from "@hookform/resolvers/zod";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import { useForm } from "react-hook-form";
import { z } from "zod";
import { showServerErrors } from "../../shared/api/formErrors";
import { Button } from "../../shared/components/Button";
import { Fact, Facts } from "../../shared/components/Facts";
import { TextField } from "../../shared/components/Field";
import { Notice } from "../../shared/components/Notice";
import { QueryView } from "../../shared/components/QueryView";
import { Time } from "../../shared/components/Time";
import { usePageTitle } from "../../shared/usePageTitle";
import { sessionKey } from "../auth/session";
import { workspaceKeys, workspaceQuery, workspacesApi } from "./api";
import { useWorkspace } from "./workspace";

const schema = z.object({
  name: z.string().trim().min(1, "Name the workspace.").max(150),
});

function NameForm({ name }: { name: string }) {
  const { id } = useWorkspace();
  const client = useQueryClient();
  const [saved, setSaved] = useState(false);
  const form = useForm({ resolver: zodResolver(schema), defaultValues: { name } });
  const rename = useMutation({
    mutationFn: (values: z.infer<typeof schema>) => workspacesApi.rename(id, values.name),
    onMutate: () => {
      setSaved(false);
    },
    onSuccess: async (workspace) => {
      client.setQueryData(workspaceKeys.details(id), workspace);
      form.reset({ name: workspace.name });
      setSaved(true);
      // The menu takes the name from the session.
      await client.invalidateQueries({ queryKey: sessionKey });
    },
    onError: (error) => {
      showServerErrors(error, form.setError, { "Workspaces.InvalidName": "name" });
    },
  });
  const { errors, isDirty } = form.formState;

  return (
    <form
      noValidate
      className="grid gap-4"
      onSubmit={(event) => {
        void form.handleSubmit((values) => {
          rename.mutate(values);
        })(event);
      }}
    >
      {saved && !isDirty && <Notice tone="good">The new name is saved.</Notice>}
      {errors.root?.server?.message !== undefined && (
        <Notice tone="bad">{errors.root.server.message}</Notice>
      )}
      <TextField
        label="Name"
        autoComplete="off"
        error={errors.name?.message}
        {...form.register("name")}
      />
      <div>
        <Button type="submit" look="primary" busy={rename.isPending} disabled={!isDirty}>
          Save
        </Button>
      </div>
    </form>
  );
}

export function WorkspaceSettingsPage() {
  usePageTitle("Workspace settings");
  const { id } = useWorkspace();
  const workspace = useQuery(workspaceQuery(id));

  return (
    <div className="grid max-w-xl gap-6 p-5">
      <h1 className="text-xl font-semibold">Workspace settings</h1>
      <QueryView query={workspace} loading="Loading the workspace…">
        {({ name, slug, createdAt }) => (
          <>
            <NameForm name={name} />
            <Facts>
              <Fact name="Short name">
                <code className="font-mono">{slug}</code>
                <p className="text-[13px] text-mute">
                  Commands on the server use it, so it stays the same.
                </p>
              </Fact>
              <Fact name="Workspace ID">
                <code className="font-mono">{id}</code>
              </Fact>
              <Fact name="Created">
                <Time value={createdAt} />
              </Fact>
            </Facts>
          </>
        )}
      </QueryView>
    </div>
  );
}
