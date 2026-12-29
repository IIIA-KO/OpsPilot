import { zodResolver } from "@hookform/resolvers/zod";
import { useMutation } from "@tanstack/react-query";
import { useForm, useWatch } from "react-hook-form";
import { z } from "zod";
import { showServerErrors } from "../../shared/api/formErrors";
import { Button } from "../../shared/components/Button";
import { SelectField, PasswordField, TextField } from "../../shared/components/Field";
import { Notice } from "../../shared/components/Notice";
import type { Provider, ProviderKind, ProviderRequest } from "./api";
import { presetIds, presets, type PresetId } from "./presets";

const count = z
  .string()
  .trim()
  .regex(/^([1-9]\d{0,8})?$/, "Enter a whole number.");

const schema = z.object({
  preset: z.enum(["anthropic", "openai", "gemini", "own"]),
  name: z
    .string()
    .trim()
    .min(1, "Name the provider.")
    .max(150, "Use at most 150 characters."),
  baseUrl: z.url({
    protocol: /^https?$/,
    error: "Enter a full address that starts with http:// or https://.",
  }),
  model: z
    .string()
    .trim()
    .min(1, "Enter the model.")
    .max(200, "Use at most 200 characters."),
  apiKey: z.string(),
  timeoutSeconds: count,
  maximumInputTokens: count,
  maximumOutputTokens: count,
});

type Values = z.infer<typeof schema>;

function toRequest(values: Values): ProviderRequest {
  const limits = {
    timeoutSeconds: values.timeoutSeconds,
    maximumInputTokens: values.maximumInputTokens,
    maximumOutputTokens: values.maximumOutputTokens,
  };

  return {
    name: values.name,
    model: values.model,
    baseUrl: values.baseUrl,
    ...(values.apiKey === "" ? {} : { apiKey: values.apiKey }),
    ...Object.fromEntries(
      Object.entries(limits)
        .filter(([, value]) => value !== "")
        .map(([key, value]) => [key, Number(value)]),
    ),
  };
}

interface ProviderFormProps {
  provider?: Provider;
  onSubmit: (request: ProviderRequest, kind: ProviderKind) => Promise<void>;
  onCancel: () => void;
}

export function ProviderForm({ provider, onSubmit, onCancel }: ProviderFormProps) {
  const form = useForm<Values>({
    resolver: zodResolver(schema),
    defaultValues: {
      preset: "anthropic",
      name: provider?.name ?? presets.anthropic.name,
      baseUrl: provider?.baseUrl ?? presets.anthropic.baseUrl,
      model: provider?.model ?? "",
      apiKey: "",
      timeoutSeconds: provider ? String(provider.timeoutSeconds) : "",
      maximumInputTokens: provider ? String(provider.maximumInputTokens) : "",
      maximumOutputTokens: provider ? String(provider.maximumOutputTokens) : "",
    },
  });
  const { errors, isSubmitting } = form.formState;
  const [preset, baseUrl] = useWatch({
    control: form.control,
    name: ["preset", "baseUrl"],
  });

  // A mutation, so that an ended session is noticed here as well.
  const save = useMutation({
    mutationFn: (values: Values) =>
      onSubmit(toRequest(values), presets[values.preset].kind),
    // The finished mutation would keep the entered secret for as long as this form is open.
    onSettled: () => {
      save.reset();
    },
  });
  const submit = form.handleSubmit(async (values) => {
    try {
      await save.mutateAsync(values);
      form.resetField("apiKey");
    } catch (error) {
      showServerErrors(error, form.setError, {
        "AiProviders.NameRequired": "name",
        "AiProviders.NameTooLong": "name",
        "AiProviders.InvalidName": "name",
        "AiProviders.NameTaken": "name",
        "AiProviders.InvalidProvider": "preset",
        "AiProviders.InvalidModel": "model",
        "AiProviders.InvalidBaseUrl": "baseUrl",
        "AiProviders.EndpointNotAllowed": "baseUrl",
        "AiProviders.InvalidApiKey": "apiKey",
        "AiProviders.ApiKeyRequired": "apiKey",
        "AiProviders.ApiKeyRequiredAgain": "apiKey",
        "AiProviders.InvalidTimeout": "timeoutSeconds",
        "AiProviders.InvalidInputTokens": "maximumInputTokens",
        "AiProviders.InvalidOutputTokens": "maximumOutputTokens",
      });
    }
  });

  const keyHint = provider?.apiKeyConfigured
    ? "A key is stored. Leave this empty to keep it."
    : preset === "own" && !provider
      ? "Leave this empty if your server needs none. Stored encrypted."
      : "Stored encrypted. Nobody can read it here again.";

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
      {provider === undefined && (
        <SelectField
          label="Service"
          error={errors.preset?.message}
          {...form.register("preset", {
            onChange: (event: { target: { value: PresetId } }) => {
              const chosen = presets[event.target.value];
              form.setValue("name", chosen.name);
              form.setValue("baseUrl", chosen.baseUrl);
              form.clearErrors();
            },
          })}
        >
          {presetIds.map((id) => (
            <option key={id} value={id}>
              {presets[id].label}
            </option>
          ))}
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
        placeholder="https://models.example.com/v1"
        hint={
          preset === "own" && !provider
            ? "With the version path, such as /v1. The person who runs this server has to allow a private address first."
            : undefined
        }
        error={errors.baseUrl?.message}
        {...form.register("baseUrl")}
      />
      {provider?.consentedAt != null && baseUrl !== provider.baseUrl && (
        <Notice tone="warn">
          A new address ends the permission to receive evidence. You can give it again
          after saving.
        </Notice>
      )}
      <TextField
        label="Model"
        autoComplete="off"
        spellCheck={false}
        hint="The exact name from the documentation of the service. A stronger model finds more."
        error={errors.model?.message}
        {...form.register("model")}
      />
      <PasswordField
        label="API key"
        autoComplete="off"
        hint={keyHint}
        error={errors.apiKey?.message}
        {...form.register("apiKey")}
      />
      <details open={provider !== undefined}>
        <summary className="font-medium">Limits</summary>
        <div className="mt-3 grid gap-4">
          <TextField
            label="Timeout in seconds"
            inputMode="numeric"
            hint="Empty means the default."
            error={errors.timeoutSeconds?.message}
            {...form.register("timeoutSeconds")}
          />
          <TextField
            label="Most tokens to send"
            inputMode="numeric"
            hint="Empty means the default."
            error={errors.maximumInputTokens?.message}
            {...form.register("maximumInputTokens")}
          />
          <TextField
            label="Most tokens to receive"
            inputMode="numeric"
            hint="Empty means the default."
            error={errors.maximumOutputTokens?.message}
            {...form.register("maximumOutputTokens")}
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
