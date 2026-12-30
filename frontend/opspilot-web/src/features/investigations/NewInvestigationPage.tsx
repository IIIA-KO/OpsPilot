import { zodResolver } from "@hookform/resolvers/zod";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useEffect, useRef } from "react";
import { useForm, useWatch } from "react-hook-form";
import { Link, useNavigate, useLocation } from "react-router";
import { z } from "zod";
import { showServerErrors } from "../../shared/api/formErrors";
import { BackLink } from "../../shared/components/BackLink";
import { Button, ButtonLink } from "../../shared/components/Button";
import { TextAreaField, TextField } from "../../shared/components/Field";
import { Notice } from "../../shared/components/Notice";
import { QueryView } from "../../shared/components/QueryView";
import { usePageTitle } from "../../shared/usePageTitle";
import { keepSearch } from "../../shared/useSearchParam";
import { providersQuery, settingsQuery, labelOf } from "../ai/api";
import {
  integrationsQuery,
  providerNames,
  type IntegrationSummary,
} from "../integrations/api";
import { useWorkspace } from "../workspaces/workspace";
import { investigationKeys, investigationsApi, type InvestigationRequest } from "./api";

const minute = 60_000;
const presets = {
  "15": "15 minutes",
  "60": "1 hour",
  "360": "6 hours",
  "1440": "24 hours",
};
const maximumIntegrations = 10;

const schema = z
  .object({
    title: z
      .string()
      .trim()
      .min(1, "Give it a short title.")
      .max(200, "Use at most 200 characters."),
    description: z
      .string()
      .trim()
      .min(1, "Describe the problem. The AI looks for the cause of what you write here.")
      .max(2000, "Use at most 2,000 characters."),
    impact: z.string().trim().max(2000, "Use at most 2,000 characters."),
    period: z.enum(["15", "60", "360", "1440", "custom"]),
    from: z.string(),
    to: z.string(),
    serviceName: z.string().trim().max(200, "Use at most 200 characters."),
    integrationIds: z
      .array(z.string())
      .min(1, "Choose at least one data source.")
      .max(maximumIntegrations, "Choose at most 10 data sources."),
  })
  .superRefine((values, context) => {
    if (values.period !== "custom") {
      return;
    }

    const issue = (path: "from" | "to", message: string) => {
      context.addIssue({ code: "custom", path: [path], message });
    };
    const from = Date.parse(values.from);
    const to = Date.parse(values.to);
    if (Number.isNaN(from)) {
      issue("from", "Enter the start.");
    } else if (from > Date.now()) {
      issue("from", "The start is in the future.");
    }

    if (Number.isNaN(to)) {
      issue("to", "Enter the end.");
    } else if (to <= from) {
      issue("to", "The end must be after the start.");
    } else if (to - from > 1440 * minute) {
      issue("to", "Choose at most 24 hours.");
    }
  });

type Values = z.infer<typeof schema>;

const localInput = (time: number) =>
  new Date(time - new Date(time).getTimezoneOffset() * minute).toISOString().slice(0, 16);

function rangeOf({ period, from, to }: Values) {
  const end = period === "custom" ? new Date(to) : new Date();
  const start =
    period === "custom"
      ? new Date(from)
      : new Date(end.getTime() - Number(period) * minute);

  return { from: start.toISOString(), to: end.toISOString() };
}

const toRequest = (values: Values): InvestigationRequest => ({
  title: values.title,
  description: values.description,
  ...(values.impact === "" ? {} : { impact: values.impact }),
  timeRange: rangeOf(values),
  integrationIds: values.integrationIds,
  ...(values.serviceName === "" ? {} : { context: { serviceName: values.serviceName } }),
});

const newKey = () =>
  Array.from(crypto.getRandomValues(new Uint8Array(16)), (byte) =>
    byte.toString(16).padStart(2, "0"),
  ).join("");

const useKeptFilters = () =>
  keepSearch(useLocation().search, ["search", "status", "page"]);

function WhatHappens() {
  const { id, path } = useWorkspace();
  const settings = useQuery(settingsQuery(id));
  const providers = useQuery(providersQuery(id));
  if (settings.data === undefined || providers.data === undefined) {
    return null;
  }

  const provider = providers.data.find(
    (item) => item.id === settings.data.defaultProviderId && item.consented,
  );

  return (
    <p className="text-[14px] text-mute">
      OpsPilot only reads from the chosen data sources.{" "}
      {settings.data.analysisEnabled && provider !== undefined ? (
        <>
          What you write here and the collected evidence then go to {labelOf(provider)}.
          Secrets that OpsPilot recognizes are masked, but do not enter any.
        </>
      ) : (
        <>
          AI analysis is off, so you will get the evidence without an explanation.{" "}
          <Link to={`${path}/ai-settings`}>AI settings</Link>
        </>
      )}
    </p>
  );
}

function InvestigationForm({ integrations }: { integrations: IntegrationSummary[] }) {
  const { id: workspaceId, path } = useWorkspace();
  const client = useQueryClient();
  const navigate = useNavigate();
  const form = useForm<Values>({
    resolver: zodResolver(schema),
    defaultValues: {
      title: "",
      description: "",
      impact: "",
      period: "60",
      from: "",
      to: "",
      serviceName: "",
      integrationIds: integrations.slice(0, maximumIntegrations).map((item) => item.id),
    },
  });
  const { errors } = form.formState;
  const { setFocus } = form;
  const kept = useKeptFilters();
  useEffect(() => {
    // On a phone the keyboard would cover the form.
    if (matchMedia("(pointer: fine)").matches) {
      setFocus("title");
    }
  }, [setFocus]);
  const period = useWatch({ control: form.control, name: "period" });

  // After a lost answer the same request is sent again, so it cannot start twice.
  const attempt = useRef<{ values: string; request: InvestigationRequest; key: string }>(
    null,
  );
  const create = useMutation({
    mutationFn: (values: Values) => {
      const text = JSON.stringify(values);
      if (attempt.current?.values !== text) {
        attempt.current = { values: text, request: toRequest(values), key: newKey() };
      }

      return investigationsApi.create(
        workspaceId,
        attempt.current.request,
        attempt.current.key,
      );
    },
    onSuccess: ({ id }) => {
      void client.invalidateQueries({ queryKey: investigationKeys.lists(workspaceId) });
      void navigate(`${path}/investigations/${id}`);
    },
    onError: (error) => {
      showServerErrors(error, form.setError, {
        "Investigations.TitleRequired": "title",
        "Investigations.TitleTooLong": "title",
        "Investigations.DescriptionTooLong": "description",
        "Investigations.ImpactTooLong": "impact",
        "Investigations.InvalidServiceName": "serviceName",
        "Investigations.ServiceNameTooLong": "serviceName",
        "Investigations.InvalidTimeRange": "to",
        "Investigations.TimeRangeTooLong": "to",
        "Investigations.TimeRangeInFuture": "from",
        "Investigations.IntegrationsRequired": "integrationIds",
        "Investigations.TooManyIntegrations": "integrationIds",
        "Investigations.UnknownIntegration": "integrationIds",
        "Investigations.IntegrationDisabled": "integrationIds",
      });
    },
  });

  return (
    <form
      noValidate
      className="grid max-w-2xl gap-x-10 gap-y-5 @min-[54rem]:max-w-none @min-[54rem]:grid-cols-[minmax(0,42rem)_20rem]"
      onSubmit={(event) => {
        void form.handleSubmit((values) => {
          create.mutate(values);
        })(event);
      }}
    >
      {errors.root?.server?.message !== undefined && (
        <div className="col-span-full">
          <Notice tone="bad">{errors.root.server.message}</Notice>
        </div>
      )}
      <div className="grid content-start gap-5">
        <TextField
          label="Title"
          placeholder="Orders fail with 502"
          autoComplete="off"
          error={errors.title?.message}
          {...form.register("title")}
        />
        <TextAreaField
          label="What is going wrong?"
          placeholder="Since about 14:05 many orders end with an error page. We released orders-service at 14:00."
          hint="What people see, since when, and what changed before it. The AI looks for the cause of this. It treats it as your report, not as proof."
          error={errors.description?.message}
          {...form.register("description")}
        />
        <TextAreaField
          label="What bad effect does it have, and on whom? (optional)"
          placeholder="Customers cannot pay. About one order in three is lost."
          hint="Leave it empty if you do not know yet."
          error={errors.impact?.message}
          {...form.register("impact")}
        />
        <fieldset
          aria-describedby={period === "custom" ? "time-zone" : undefined}
          className="grid gap-2"
        >
          <legend className="mb-1 font-medium">When did it happen?</legend>
          <div className="flex flex-wrap gap-2">
            {[
              ...Object.entries(presets).map(
                ([value, name]) => [value, `Last ${name}`] as const,
              ),
              ["custom", "Exact time"] as const,
            ].map(([value, name]) => (
              <label
                key={value}
                className="inline-flex min-h-9 cursor-pointer items-center rounded-ui border border-field bg-panel px-3 py-1.5 pointer-coarse:min-h-11 transition-colors duration-150 hover:bg-soft has-checked:border-accent has-checked:bg-soft has-checked:font-medium has-focus-visible:outline-3 has-focus-visible:outline-offset-2 has-focus-visible:outline-accent"
              >
                <input
                  type="radio"
                  value={value}
                  className="sr-only"
                  {...form.register("period", {
                    onChange: () => {
                      if (value === "custom" && form.getValues("from") === "") {
                        const now = Date.now();
                        form.setValue("from", localInput(now - Number(period) * minute));
                        form.setValue("to", localInput(now));
                      }
                    },
                  })}
                />
                {name}
              </label>
            ))}
          </div>
          {period === "custom" && (
            <div className="mt-1 grid gap-x-4 gap-y-3 sm:grid-cols-2">
              <TextField
                label="From"
                type="datetime-local"
                error={errors.from?.message}
                {...form.register("from")}
              />
              <TextField
                label="To"
                type="datetime-local"
                error={errors.to?.message}
                {...form.register("to")}
              />
              <p id="time-zone" className="text-[13px] text-mute sm:col-span-2">
                In your time zone, at most 24 hours. The results are shown in UTC.
              </p>
            </div>
          )}
        </fieldset>
      </div>
      <div className="grid content-start gap-5">
        <TextField
          label="Service (optional)"
          placeholder="api-gateway"
          autoComplete="off"
          hint="Empty looks at every service, which also finds a cause in another one."
          error={errors.serviceName?.message}
          {...form.register("serviceName")}
        />
        <fieldset
          aria-describedby={errors.integrationIds ? "sources-error" : undefined}
          className="grid gap-1.5"
        >
          <legend className="mb-1 font-medium">Where should OpsPilot look?</legend>
          {integrations.map((item) => (
            <label
              key={item.id}
              className="flex cursor-pointer items-center gap-2.5 pointer-coarse:min-h-11"
            >
              <input
                type="checkbox"
                value={item.id}
                className="size-4 accent-accent"
                {...form.register("integrationIds")}
              />
              {item.name}
              <span className="text-mute">{providerNames[item.provider]}</span>
            </label>
          ))}
          {errors.integrationIds?.message !== undefined && (
            <p id="sources-error" className="text-[13px] font-medium text-bad">
              {errors.integrationIds.message}
            </p>
          )}
        </fieldset>
        <WhatHappens />
        <div className="flex flex-wrap gap-2">
          <Button type="submit" look="primary" busy={create.isPending}>
            Start the investigation
          </Button>
          <ButtonLink to={`${path}/investigations${kept}`}>Cancel</ButtonLink>
        </div>
      </div>
    </form>
  );
}

export function NewInvestigationPage() {
  usePageTitle("New investigation");
  const { id, path, canInvestigate, canManage, demo } = useWorkspace();
  const integrations = useQuery(integrationsQuery(id));
  const kept = useKeptFilters();

  return (
    <div className="@container grid gap-4 p-5">
      <BackLink to={`${path}/investigations${kept}`}>All investigations</BackLink>
      <h2 className="text-xl font-semibold">New investigation</h2>
      {canInvestigate ? (
        <QueryView query={integrations} loading="Loading the data sources…">
          {(items) => {
            const active = items.filter((item) => item.status === "active");

            return active.length === 0 ? (
              <>
                <Notice tone="info">
                  An investigation needs at least one connected data source.
                  {!canManage && " An owner or admin of this workspace can add one."}
                </Notice>
                {canManage && (
                  <div>
                    <ButtonLink to={`${path}/integrations`} look="primary">
                      Connect a data source
                    </ButtonLink>
                  </div>
                )}
              </>
            ) : (
              <InvestigationForm integrations={active} />
            );
          }}
        </QueryView>
      ) : demo ? (
        <Notice tone="info">
          In the demo, investigations start from the{" "}
          <Link to={`${path}/demo`}>Demo page</Link>.
        </Notice>
      ) : (
        <Notice tone="info">Your role in this workspace can only read.</Notice>
      )}
    </div>
  );
}
