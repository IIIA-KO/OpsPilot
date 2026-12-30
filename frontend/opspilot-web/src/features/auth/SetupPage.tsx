import { zodResolver } from "@hookform/resolvers/zod";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import { useForm } from "react-hook-form";
import { Link, Navigate, useNavigate } from "react-router";
import { z } from "zod";
import { ApiError, messageOf } from "../../shared/api/errors";
import { showServerErrors } from "../../shared/api/formErrors";
import { Button } from "../../shared/components/Button";
import { PasswordField, TextField } from "../../shared/components/Field";
import { Notice } from "../../shared/components/Notice";
import { SetupSteps } from "../../shared/components/SetupSteps";
import { usePageTitle } from "../../shared/usePageTitle";
import { authApi } from "./api";
import { PublicPage } from "./PublicPage";
import { startSession, useSession } from "./session";

const schema = z.object({
  code: z.string().trim().min(1, "Enter the setup code."),
  displayName: z.string().trim().min(1, "Enter your name.").max(150),
  email: z.string().trim().min(1, "Enter your email.").max(320),
  password: z.string().min(1, "Choose a password.").max(1024),
  workspaceName: z.string().trim().min(1, "Name the workspace.").max(150),
  workspaceSlug: z.string().trim().max(100),
});

export function SetupPage() {
  usePageTitle("Set up");
  const client = useQueryClient();
  const navigate = useNavigate();
  const session = useSession();
  const setup = useQuery({
    queryKey: ["setup"],
    queryFn: ({ signal }) => authApi.getSetup(signal),
  });
  const form = useForm({
    resolver: zodResolver(schema),
    defaultValues: {
      code: "",
      displayName: "",
      email: "",
      password: "",
      workspaceName: "",
      workspaceSlug: "",
    },
  });
  const [askForSlug, setAskForSlug] = useState(false);
  const complete = useMutation({
    mutationFn: async ({ workspaceSlug, ...values }: z.infer<typeof schema>) => {
      await authApi.completeSetup(
        workspaceSlug === "" ? values : { ...values, workspaceSlug },
      );

      // The account exists from here on, so a failed sign-in must not send the form again.
      return authApi
        .signIn({ email: values.email, password: values.password })
        .catch(() => null);
    },
    onSuccess: async (account) => {
      form.reset();
      client.setQueryData(["setup"], { available: false, demo: false });
      if (account) {
        startSession(client, account);
      }

      await navigate(account ? "/" : "/login", {
        replace: true,
        state: account ? null : { registered: true },
      });
    },
    onError: (error) => {
      if (
        error instanceof ApiError &&
        (error.has("Workspaces.InvalidSlug") || error.has("Workspaces.SlugTaken"))
      ) {
        setAskForSlug(true);
      }

      showServerErrors(error, form.setError, {
        "Accounts.InvalidSetupCode": "code",
        "Accounts.InvalidEmail": "email",
        "Accounts.EmailTaken": "email",
        "Accounts.InvalidDisplayName": "displayName",
        "Accounts.InvalidPassword": "password",
        "Accounts.PasswordTooShort": "password",
        "Workspaces.InvalidName": "workspaceName",
        "Workspaces.InvalidSlug": "workspaceSlug",
        "Workspaces.SlugTaken": "workspaceSlug",
      });
    },
  });

  if (session.data?.account) {
    return <Navigate to="/" replace />;
  }

  if (setup.isPending) {
    return (
      <PublicPage>
        <p role="status">Loading…</p>
      </PublicPage>
    );
  }

  if (setup.data?.demo) {
    return <Navigate to="/login" replace />;
  }

  if (setup.data?.available === false && !complete.isPending) {
    return (
      <PublicPage>
        <h1 className="text-2xl font-semibold">Setup is finished</h1>
        <p>
          This installation already has an owner. <Link to="/login">Sign in</Link>
        </p>
      </PublicPage>
    );
  }

  const { errors } = form.formState;

  return (
    <PublicPage wide>
      <div className="grid gap-8 md:grid-cols-[15rem_minmax(0,1fr)] md:gap-14">
        <SetupSteps
          steps={[
            { title: "Create your account", state: "now" },
            { title: "Connect a data source", state: "later" },
            { title: "Add an AI provider", note: "Optional", state: "later" },
          ]}
        />
        <div className="grid content-start gap-5">
          <div className="grid gap-1.5">
            <h1 className="text-2xl font-semibold">Set up OpsPilot</h1>
            <p className="text-mute">
              You become the owner of the first workspace. The setup code proves that you
              run this server.
            </p>
          </div>
          {setup.isError && <Notice tone="bad">{messageOf(setup.error)}</Notice>}
          <form
            noValidate
            className="grid gap-4"
            onSubmit={(event) => {
              void form.handleSubmit((values) => {
                complete.mutate(values);
              })(event);
            }}
          >
            {errors.root?.server?.message !== undefined && (
              <Notice tone="bad">{errors.root.server.message}</Notice>
            )}
            <TextField
              label="Setup code"
              autoComplete="off"
              spellCheck={false}
              error={errors.code?.message}
              hint={
                <>
                  Run this on the server:{" "}
                  <code className="font-mono">
                    docker compose run --rm migrate create-setup-code
                  </code>
                </>
              }
              {...form.register("code")}
            />
            <TextField
              label="Your name"
              autoComplete="name"
              error={errors.displayName?.message}
              {...form.register("displayName")}
            />
            <TextField
              label="Email"
              type="email"
              autoComplete="username"
              error={errors.email?.message}
              {...form.register("email")}
            />
            <PasswordField
              label="Password"
              autoComplete="new-password"
              hint="At least 12 characters, unless the server asks for another length."
              error={errors.password?.message}
              {...form.register("password")}
            />
            <TextField
              label="Workspace name"
              autoComplete="organization"
              hint="Usually the name of your team."
              error={errors.workspaceName?.message}
              {...form.register("workspaceName")}
            />
            {askForSlug && (
              <TextField
                label="Short name"
                autoComplete="off"
                hint="Latin letters, digits and hyphens, such as my-team. Commands on the server use it."
                error={errors.workspaceSlug?.message}
                {...form.register("workspaceSlug")}
              />
            )}
            <div>
              <Button type="submit" look="primary" busy={complete.isPending}>
                Save and continue
              </Button>
            </div>
          </form>
        </div>
      </div>
    </PublicPage>
  );
}
