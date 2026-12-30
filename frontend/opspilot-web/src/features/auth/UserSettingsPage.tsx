import { zodResolver } from "@hookform/resolvers/zod";
import { useMutation } from "@tanstack/react-query";
import { useState } from "react";
import { useForm } from "react-hook-form";
import { z } from "zod";
import { showServerErrors } from "../../shared/api/formErrors";
import { Button } from "../../shared/components/Button";
import { SelectField, PasswordField } from "../../shared/components/Field";
import { Notice } from "../../shared/components/Notice";
import { setTheme, useTheme, type ThemeChoice } from "../../shared/theme/theme";
import { usePageTitle } from "../../shared/usePageTitle";
import { authApi } from "./api";
import { useAccount } from "./session";

const schema = z
  .object({
    current: z.string().min(1, "Enter your current password."),
    next: z.string().min(1, "Choose a new password.").max(1024),
    repeated: z.string(),
  })
  .refine((values) => values.next === values.repeated, {
    path: ["repeated"],
    error: "The two new passwords are different.",
  });

export function UserSettingsPage() {
  usePageTitle("Your settings");
  const account = useAccount();
  const theme = useTheme();
  const form = useForm({
    resolver: zodResolver(schema),
    defaultValues: { current: "", next: "", repeated: "" },
  });
  const [changed, setChanged] = useState(false);
  const change = useMutation({
    mutationFn: ({ current, next }: z.infer<typeof schema>) =>
      authApi.changePassword(current, next),
    onMutate: () => {
      setChanged(false);
    },
    onSuccess: () => {
      form.reset();
      setChanged(true);
    },
    onError: (error) => {
      showServerErrors(error, form.setError, {
        "Accounts.InvalidCurrentPassword": "current",
        "Accounts.InvalidPassword": "next",
        "Accounts.PasswordTooShort": "next",
      });
    },
    // The finished mutation would keep both passwords for as long as this page is open.
    onSettled: () => {
      change.reset();
    },
  });
  const { errors } = form.formState;

  return (
    <div className="grid max-w-xl gap-9 p-5">
      <div>
        <h1 className="text-xl font-semibold">Your settings</h1>
        <p className="text-mute">
          {account.displayName}, {account.email}
        </p>
      </div>
      <SelectField
        label="Appearance"
        value={theme}
        onChange={(event) => {
          setTheme(event.target.value as ThemeChoice);
        }}
      >
        <option value="system">Same as this device</option>
        <option value="light">Light</option>
        <option value="dark">Dark</option>
      </SelectField>
      {!account.demo && (
        <section aria-labelledby="password-heading" className="grid gap-4">
          <div>
            <h2 id="password-heading" className="text-lg font-semibold">
              Change password
            </h2>
            <p className="text-mute">
              You stay signed in here and are signed out everywhere else.
            </p>
          </div>
          <form
            noValidate
            className="grid gap-4"
            onSubmit={(event) => {
              void form.handleSubmit((values) => {
                change.mutate(values);
              })(event);
            }}
          >
            {changed && <Notice tone="good">Your password is changed.</Notice>}
            {errors.root?.server?.message !== undefined && (
              <Notice tone="bad">{errors.root.server.message}</Notice>
            )}
            <input type="hidden" autoComplete="username" value={account.email} readOnly />
            <PasswordField
              label="Current password"
              autoComplete="current-password"
              error={errors.current?.message}
              {...form.register("current")}
            />
            <PasswordField
              label="New password"
              autoComplete="new-password"
              error={errors.next?.message}
              {...form.register("next")}
            />
            <PasswordField
              label="Repeat the new password"
              autoComplete="new-password"
              error={errors.repeated?.message}
              {...form.register("repeated")}
            />
            <div>
              <Button type="submit" look="primary" busy={change.isPending}>
                Change password
              </Button>
            </div>
          </form>
        </section>
      )}
    </div>
  );
}
