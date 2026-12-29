import { zodResolver } from "@hookform/resolvers/zod";
import { useMutation } from "@tanstack/react-query";
import { useForm, useWatch } from "react-hook-form";
import { z } from "zod";
import { showServerErrors } from "../../shared/api/formErrors";
import { Button } from "../../shared/components/Button";
import { SelectField, PasswordField, TextField } from "../../shared/components/Field";
import { Notice } from "../../shared/components/Notice";
import {
  providerNames,
  type CredentialsRequest,
  type Integration,
  type IntegrationProvider,
  type IntegrationRequest,
} from "./api";

const schema = z
  .object({
    provider: z.enum(["prometheus", "loki"]),
    name: z
      .string()
      .trim()
      .min(1, "Name the data source.")
      .max(150, "Use at most 150 characters."),
    baseUrl: z.url({
      protocol: /^https?$/,
      error: "Enter a full address that starts with http:// or https://.",
    }),
    timeoutSeconds: z
      .string()
      .trim()
      .regex(/^([1-9]\d{0,3})?$/, "Enter whole seconds."),
    serviceLabel: z
      .string()
      .trim()
      .regex(/^([A-Za-z_]\w{0,99})?$/, "Use letters, digits and underscores."),
    access: z.enum(["keep", "none", "bearerToken", "basic"]),
    token: z.string(),
    userName: z.string(),
    password: z.string(),
  })
  .superRefine((values, context) => {
    const required = (path: "token" | "userName" | "password", message: string) => {
      if (values[path] === "") {
        context.addIssue({ code: "custom", path: [path], message });
      }
    };
    if (values.access === "bearerToken") {
      required("token", "Enter the token.");
    }

    if (values.access === "basic") {
      required("userName", "Enter the user name.");
      required("password", "Enter the password.");
    }
  });

type Values = z.infer<typeof schema>;

function toCredentials(values: Values): CredentialsRequest | undefined {
  switch (values.access) {
    case "keep":
      return undefined;
    case "none":
      return { type: "none" };
    case "bearerToken":
      return { type: "bearerToken", value: values.token };
    case "basic":
      return { type: "basic", userName: values.userName, password: values.password };
  }
}

function toRequest(values: Values): IntegrationRequest {
  const credentials = toCredentials(values);

  return {
    name: values.name,
    configuration: {
      baseUrl: values.baseUrl,
      ...(values.timeoutSeconds === ""
        ? {}
        : { timeoutSeconds: Number(values.timeoutSeconds) }),
      ...(values.serviceLabel === "" ? {} : { serviceLabel: values.serviceLabel }),
    },
    ...(credentials === undefined ? {} : { credentials }),
  };
}

interface IntegrationFormProps {
  integration?: Integration;
  onSubmit: (request: IntegrationRequest, provider: IntegrationProvider) => Promise<void>;
  onCancel: () => void;
}

export function IntegrationForm({
  integration,
  onSubmit,
  onCancel,
}: IntegrationFormProps) {
  const form = useForm<Values>({
    resolver: zodResolver(schema),
    defaultValues: {
      provider: integration?.provider ?? "prometheus",
      name: integration?.name ?? "",
      baseUrl: integration?.configuration.baseUrl ?? "",
      timeoutSeconds: integration ? String(integration.configuration.timeoutSeconds) : "",
      serviceLabel: integration?.configuration.serviceLabel ?? "",
      access: integration ? "keep" : "none",
      token: "",
      userName: "",
      password: "",
    },
  });
  const { errors, isSubmitting } = form.formState;
  const [access, provider] = useWatch({
    control: form.control,
    name: ["access", "provider"],
  });

  // A mutation, so that an ended session is noticed here as well.
  const save = useMutation({
    mutationFn: (values: Values) => onSubmit(toRequest(values), values.provider),
    // The finished mutation would keep the entered secret for as long as this form is open.
    onSettled: () => {
      save.reset();
    },
  });
  const submit = form.handleSubmit(async (values) => {
    try {
      await save.mutateAsync(values);
      form.resetField("token");
      form.resetField("userName");
      form.resetField("password");
    } catch (error) {
      showServerErrors(error, form.setError, {
        "Integrations.NameRequired": "name",
        "Integrations.NameTooLong": "name",
        "Integrations.InvalidName": "name",
        "Integrations.NameTaken": "name",
        "Integrations.InvalidProvider": "provider",
        "Integrations.InvalidBaseUrl": "baseUrl",
        "Integrations.EndpointNotAllowed": "baseUrl",
        "Integrations.InvalidTimeout": "timeoutSeconds",
        "Integrations.InvalidServiceLabel": "serviceLabel",
        "Integrations.InvalidCredentialType": "access",
        "Integrations.CredentialsRequired": "access",
        "Integrations.InvalidToken": "token",
        "Integrations.InvalidBasicCredentials": "userName",
      });
    }
  });

  return (
    <form
      noValidate
      className="grid max-w-xl gap-4"
      onSubmit={(event) => {
        void submit(event);
      }}
    >
      {errors.root?.server?.message !== undefined && (
        <Notice tone="bad">{errors.root.server.message}</Notice>
      )}
      {integration === undefined && (
        <SelectField
          label="Type"
          error={errors.provider?.message}
          {...form.register("provider")}
        >
          <option value="prometheus">Prometheus (metrics)</option>
          <option value="loki">Loki (logs)</option>
        </SelectField>
      )}
      <TextField
        label="Name"
        autoComplete="off"
        error={errors.name?.message}
        {...form.register("name")}
      />
      <TextField
        label="Base URL"
        type="url"
        autoComplete="off"
        placeholder={
          provider === "loki"
            ? "https://loki.example.com"
            : "https://prometheus.example.com"
        }
        hint="The address as the OpsPilot server sees it. OpsPilot only reads from it."
        error={errors.baseUrl?.message}
        {...form.register("baseUrl")}
      />
      <SelectField
        label="Access"
        error={errors.access?.message}
        {...form.register("access")}
      >
        {integration !== undefined && (
          <option value="keep">
            {integration.authenticationConfigured
              ? "Keep the stored credentials"
              : "Keep without credentials"}
          </option>
        )}
        <option value="none">
          {integration?.authenticationConfigured === true
            ? "Remove the stored credentials"
            : "No credentials"}
        </option>
        <option value="bearerToken">Bearer token</option>
        <option value="basic">User name and password</option>
      </SelectField>
      {access === "bearerToken" && (
        <PasswordField
          label="Token"
          autoComplete="off"
          hint="Stored encrypted. Nobody can read it here again."
          error={errors.token?.message}
          {...form.register("token")}
        />
      )}
      {access === "basic" && (
        <>
          <TextField
            label="User name"
            autoComplete="off"
            error={errors.userName?.message}
            {...form.register("userName")}
          />
          <PasswordField
            label="Password"
            autoComplete="new-password"
            hint="Stored encrypted. Nobody can read it here again."
            error={errors.password?.message}
            {...form.register("password")}
          />
        </>
      )}
      <details open={integration !== undefined}>
        <summary className="font-medium">More options</summary>
        <div className="mt-3 grid gap-4">
          <TextField
            label="Service label"
            autoComplete="off"
            hint={`The ${providerNames[provider]} label that holds the service name. Empty means the default.`}
            error={errors.serviceLabel?.message}
            {...form.register("serviceLabel")}
          />
          <TextField
            label="Timeout in seconds"
            inputMode="numeric"
            hint="Empty means the default."
            error={errors.timeoutSeconds?.message}
            {...form.register("timeoutSeconds")}
          />
        </div>
      </details>
      <div className="flex flex-wrap gap-2">
        <Button type="submit" look="primary" busy={isSubmitting}>
          Save and test
        </Button>
        <Button onClick={onCancel} disabled={isSubmitting}>
          Cancel
        </Button>
      </div>
    </form>
  );
}
