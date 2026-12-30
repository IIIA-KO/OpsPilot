import { zodResolver } from "@hookform/resolvers/zod";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import { useForm } from "react-hook-form";
import { Navigate, useLocation } from "react-router";
import { z } from "zod";
import { ApiError, messageOf } from "../../shared/api/errors";
import { Button } from "../../shared/components/Button";
import { PasswordField, TextField } from "../../shared/components/Field";
import { Notice } from "../../shared/components/Notice";
import { usePageTitle } from "../../shared/usePageTitle";
import { authApi } from "./api";
import { PublicPage } from "./PublicPage";
import { startSession, useSession } from "./session";

const schema = z.object({
  email: z.string().trim().min(1, "Enter your email."),
  password: z.string().min(1, "Enter your password."),
});

export interface LoginState {
  from?: string;
  registered?: boolean;
}

function DemoSignIn({ expired }: { expired: boolean }) {
  const client = useQueryClient();
  const signIn = useMutation({
    mutationFn: authApi.signInDemo,
    onSuccess: (account) => {
      startSession(client, account);
    },
  });
  const { error } = signIn;

  return (
    <PublicPage>
      <h1 className="text-2xl font-semibold">Try OpsPilot</h1>
      {expired && !signIn.isError && (
        <Notice tone="info">Your session has ended. Start the demo again.</Notice>
      )}
      <p>
        This is a demo. You start an incident in a small sample shop, and OpsPilot
        investigates it from the metrics and logs.
      </p>
      <p>
        It uses made-up data only. All visitors share one workspace, so you see what
        others start, and they see what you start.
      </p>
      {error !== null && (
        <Notice tone="bad">
          {error instanceof ApiError && error.has("Demo.NotPrepared")
            ? "The demo is not ready yet. Try again in a few minutes."
            : messageOf(error)}
        </Notice>
      )}
      <Button
        look="primary"
        busy={signIn.isPending}
        onClick={() => {
          signIn.mutate();
        }}
      >
        Try the demo
      </Button>
    </PublicPage>
  );
}

export function LoginPage() {
  usePageTitle("Sign in");
  const client = useQueryClient();
  const session = useSession();
  const { from = "/", registered = false } = (useLocation().state ?? {}) as LoginState;
  const setup = useQuery({
    queryKey: ["setup"],
    queryFn: ({ signal }) => authApi.getSetup(signal),
  });
  const form = useForm({
    resolver: zodResolver(schema),
    defaultValues: { email: "", password: "" },
  });
  const [failure, setFailure] = useState<string>();
  const signIn = useMutation({
    mutationFn: authApi.signIn,
    onSuccess: (account) => {
      startSession(client, account);
    },
    onMutate: () => {
      setFailure(undefined);
    },
    onError: (error) => {
      setFailure(messageOf(error));
      form.resetField("password");
      form.setFocus("password");
    },
    // The finished mutation would keep the password for as long as this page is open.
    onSettled: () => {
      signIn.reset();
    },
  });

  if (session.data?.account) {
    return <Navigate to={from} replace />;
  }

  if (setup.isPending) {
    return (
      <PublicPage>
        <p role="status">Loading…</p>
      </PublicPage>
    );
  }

  if (setup.data?.demo) {
    return <DemoSignIn expired={session.data?.expired === true} />;
  }

  if (setup.data?.available) {
    return <Navigate to="/setup" replace />;
  }

  const { errors } = form.formState;

  return (
    <PublicPage>
      <h1 className="text-2xl font-semibold">Sign in</h1>
      {session.data?.expired && failure === undefined && (
        <Notice tone="info">Your session has ended. Sign in again to continue.</Notice>
      )}
      {registered && failure === undefined && (
        <Notice tone="good">Your account is ready. Sign in to continue.</Notice>
      )}
      <form
        noValidate
        className="grid gap-4"
        onSubmit={(event) => {
          void form.handleSubmit((values) => {
            signIn.mutate(values);
          })(event);
        }}
      >
        {failure !== undefined && <Notice tone="bad">{failure}</Notice>}
        <TextField
          label="Email"
          type="email"
          autoComplete="username"
          error={errors.email?.message}
          {...form.register("email")}
        />
        <PasswordField
          label="Password"
          autoComplete="current-password"
          error={errors.password?.message}
          {...form.register("password")}
        />
        <Button type="submit" look="primary" busy={signIn.isPending}>
          Sign in
        </Button>
      </form>
      <p className="text-[13px] text-mute">
        No account yet? An owner or admin of your workspace can invite you. The person who
        runs this server can reset a forgotten password.
      </p>
    </PublicPage>
  );
}
