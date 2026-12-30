import { zodResolver } from "@hookform/resolvers/zod";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useEffect, useState } from "react";
import { useForm } from "react-hook-form";
import { Link, Navigate, useLocation, useNavigate } from "react-router";
import { z } from "zod";
import { config } from "../../config";
import { ApiError, messageOf } from "../../shared/api/errors";
import { showServerErrors } from "../../shared/api/formErrors";
import { Button } from "../../shared/components/Button";
import { PasswordField, TextField } from "../../shared/components/Field";
import { Notice } from "../../shared/components/Notice";
import { QueryView } from "../../shared/components/QueryView";
import { usePageTitle } from "../../shared/usePageTitle";
import { authApi, type InvitationPreview } from "./api";
import { PublicPage } from "./PublicPage";
import { endSession, sessionKey, startSession, useSession } from "./session";

// Kept in the memory of this page only: a code in the address would stay in the history of the browser.
function useCode(): string {
  const { hash } = useLocation();
  const navigate = useNavigate();
  const [code, setCode] = useState("");
  const received = hash.slice(1);
  if (received !== "" && received !== code) {
    setCode(received);
  }

  useEffect(() => {
    if (hash !== "") {
      void navigate({ hash: "" }, { replace: true });
    }
  }, [hash, navigate]);

  return code;
}

interface StepProps {
  code: string;
  invitation: InvitationPreview;
}

function Join({ code, invitation }: StepProps) {
  const client = useQueryClient();
  const navigate = useNavigate();
  const accept = useMutation({
    mutationFn: () => authApi.acceptInvitation(code),
    onSuccess: async ({ workspaceId }) => {
      await client.refetchQueries({ queryKey: sessionKey });
      await navigate(`/workspaces/${workspaceId}`, { replace: true });
    },
  });

  return (
    <>
      {accept.isError && (
        <Notice tone="bad">
          {messageOf(accept.error)} <Link to="/">Open your workspaces</Link>
        </Notice>
      )}
      <Button
        look="primary"
        busy={accept.isPending}
        onClick={() => {
          accept.mutate();
        }}
      >
        Join {invitation.workspaceName}
      </Button>
    </>
  );
}

function OtherAccount({ email, invitation }: { email: string; invitation: string }) {
  const client = useQueryClient();
  const signOut = useMutation({
    mutationFn: authApi.signOut,
    onSuccess: () => {
      endSession(client, false);
    },
  });

  return (
    <>
      <Notice tone="warn">
        You are signed in as {email}, but this invitation is for {invitation}.
      </Notice>
      {signOut.isError && <Notice tone="bad">{messageOf(signOut.error)}</Notice>}
      <Button
        busy={signOut.isPending}
        onClick={() => {
          signOut.mutate();
        }}
      >
        Sign out and continue
      </Button>
    </>
  );
}

const newAccount = z.object({
  displayName: z.string().trim().min(1, "Enter your name.").max(150),
  password: z.string().min(1, "Choose a password.").max(1024),
});

function Register({
  code,
  invitation,
  onHasAccount,
}: StepProps & { onHasAccount: (known: boolean) => void }) {
  const client = useQueryClient();
  const navigate = useNavigate();
  const form = useForm({
    resolver: zodResolver(newAccount),
    defaultValues: { displayName: "", password: "" },
  });
  const register = useMutation({
    mutationFn: async (values: z.infer<typeof newAccount>) => {
      await authApi.registerInvited({ code, ...values });

      // The account exists from here on, so a failed sign-in must not send the form again.
      return authApi
        .signIn({ email: invitation.email, password: values.password })
        .catch(() => null);
    },
    onSuccess: async (account) => {
      if (account) {
        startSession(client, account);
      }

      await navigate(account ? "/" : "/login", {
        replace: true,
        state: account ? null : { registered: true },
      });
    },
    onError: (error) => {
      if (error instanceof ApiError && error.has("Accounts.EmailTaken")) {
        onHasAccount(true);

        return;
      }

      showServerErrors(error, form.setError, {
        "Accounts.InvalidDisplayName": "displayName",
        "Accounts.InvalidPassword": "password",
        "Accounts.PasswordTooShort": "password",
      });
    },
  });
  const { errors } = form.formState;

  return (
    <>
      <form
        noValidate
        className="grid gap-4"
        onSubmit={(event) => {
          void form.handleSubmit((values) => {
            register.mutate(values);
          })(event);
        }}
      >
        {errors.root?.server?.message !== undefined && (
          <Notice tone="bad">{errors.root.server.message}</Notice>
        )}
        <TextField
          label="Email"
          type="email"
          autoComplete="username"
          readOnly
          value={invitation.email}
        />
        <TextField
          label="Your name"
          autoComplete="name"
          error={errors.displayName?.message}
          {...form.register("displayName")}
        />
        <PasswordField
          label="Password"
          autoComplete="new-password"
          hint="At least 12 characters, unless the server asks for another length."
          error={errors.password?.message}
          {...form.register("password")}
        />
        <Button type="submit" look="primary" busy={register.isPending}>
          Create the account and join
        </Button>
      </form>
      <div>
        <Button
          onClick={() => {
            onHasAccount(false);
          }}
        >
          I have an account already
        </Button>
      </div>
    </>
  );
}

const existingAccount = z.object({
  password: z.string().min(1, "Enter your password."),
});

function SignIn({
  invitation,
  known,
  onBack,
}: {
  invitation: InvitationPreview;
  known: boolean;
  onBack: () => void;
}) {
  const client = useQueryClient();
  const form = useForm({
    resolver: zodResolver(existingAccount),
    defaultValues: { password: "" },
  });
  const signIn = useMutation({
    mutationFn: ({ password }: z.infer<typeof existingAccount>) =>
      authApi.signIn({ email: invitation.email, password }),
    onSuccess: (account) => {
      startSession(client, account);
    },
    onError: (error) => {
      form.reset();
      form.setError("password", { message: messageOf(error) }, { shouldFocus: true });
    },
  });

  return (
    <>
      <p>
        {known && "This address has an account already. "}
        Sign in, then you can join.
      </p>
      <form
        noValidate
        className="grid gap-4"
        onSubmit={(event) => {
          void form.handleSubmit((values) => {
            signIn.mutate(values);
          })(event);
        }}
      >
        <TextField
          label="Email"
          type="email"
          autoComplete="username"
          readOnly
          value={invitation.email}
        />
        <PasswordField
          label="Password"
          autoComplete="current-password"
          error={form.formState.errors.password?.message}
          {...form.register("password")}
        />
        <Button type="submit" look="primary" busy={signIn.isPending}>
          Sign in
        </Button>
      </form>
      {!known && (
        <div>
          <Button onClick={onBack}>I have no account yet</Button>
        </div>
      )}
    </>
  );
}

function Invitation({ code, invitation }: StepProps) {
  const account = useSession().data?.account;
  const [hasAccount, setHasAccount] = useState<"no" | "said" | "known">("no");

  return (
    <>
      <div className="grid gap-1.5">
        <h1 className="text-2xl font-semibold">Join {invitation.workspaceName}</h1>
        <p className="text-mute">
          {invitation.invitedBy} invited you as {invitation.role}.
        </p>
      </div>
      {account ? (
        account.email.toLowerCase() === invitation.email.toLowerCase() ? (
          <Join code={code} invitation={invitation} />
        ) : (
          <OtherAccount email={account.email} invitation={invitation.email} />
        )
      ) : hasAccount === "no" ? (
        <Register
          code={code}
          invitation={invitation}
          onHasAccount={(known) => {
            setHasAccount(known ? "known" : "said");
          }}
        />
      ) : (
        <SignIn
          invitation={invitation}
          known={hasAccount === "known"}
          onBack={() => {
            setHasAccount("no");
          }}
        />
      )}
    </>
  );
}

export function InvitePage() {
  usePageTitle("Invitation");
  const code = useCode();
  const session = useSession();
  const setup = useQuery({
    queryKey: ["setup"],
    queryFn: ({ signal }) => authApi.getSetup(signal),
  });
  const preview = useQuery({
    queryKey: ["invitation", code],
    queryFn: () => authApi.previewInvitation(code),
    // The request carries a token of the session, so the session has to be known first.
    enabled:
      code !== "" && session.isSuccess && setup.data?.demo !== true && !setup.isPending,
    staleTime: Infinity,
    gcTime: 0,
  });

  if (setup.data?.demo) {
    return <Navigate to="/login" replace />;
  }

  return (
    <PublicPage>
      {code === "" ? (
        <>
          <h1 className="text-2xl font-semibold">Open your invitation</h1>
          <p>
            Open the full link that you were sent. If you reloaded this page, open the
            link again.
          </p>
          <p>
            <Link to="/">Go to {config.appName}</Link>
          </p>
        </>
      ) : session.isError ? (
        <Notice tone="bad">{messageOf(session.error)}</Notice>
      ) : (
        <QueryView query={preview} loading="Loading the invitation…">
          {(invitation) => <Invitation key={code} code={code} invitation={invitation} />}
        </QueryView>
      )}
    </PublicPage>
  );
}
