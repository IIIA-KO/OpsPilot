import { Check, LoaderCircle } from "lucide-react";
import { Link } from "react-router";

export interface SetupStep {
  title: string;
  note?: string;
  to?: string;
  state: "done" | "now" | "busy" | "later";
}

const marks: Record<SetupStep["state"], string> = {
  done: "border-good bg-good text-panel",
  now: "border-accent",
  busy: "border-accent",
  later: "border-line",
};

const names: Record<SetupStep["state"], string> = {
  done: "Done: ",
  now: "Next: ",
  busy: "In progress: ",
  later: "",
};

export function SetupSteps({ steps }: { steps: SetupStep[] }) {
  return (
    <ol className="grid content-start gap-4">
      {steps.map((step, index) => (
        <li key={step.title} className="flex gap-3">
          <span
            aria-hidden="true"
            className={`grid size-6.5 shrink-0 place-items-center rounded-full border-2 text-[13px] font-semibold ${marks[step.state]}`}
          >
            {step.state === "done" && <Check size={15} />}
            {step.state === "busy" && (
              <LoaderCircle size={15} className="motion-safe:animate-spin" />
            )}
            {(step.state === "now" || step.state === "later") && index + 1}
          </span>
          <span
            className={
              step.state === "now" || step.state === "busy" ? "font-semibold" : ""
            }
          >
            <span className="sr-only">{names[step.state]}</span>
            {step.to === undefined ? step.title : <Link to={step.to}>{step.title}</Link>}
            {step.note !== undefined && (
              <span className="block text-[13px] font-normal text-mute">{step.note}</span>
            )}
          </span>
        </li>
      ))}
    </ol>
  );
}
