import type { Investigation } from "./api";

const paragraph = "max-w-[72ch] whitespace-pre-line";

export function ReportedProblem({ investigation }: { investigation: Investigation }) {
  const { description, impact, title } = investigation;

  return (
    <section className="grid content-start gap-3">
      <h3 className="text-lg font-semibold">Problem</h3>
      <p className={paragraph}>{description ?? title}</p>
      <div className="grid gap-0.5">
        <h4 className="font-medium">Reported effect</h4>
        <p className={impact === null ? "text-mute" : paragraph}>
          {impact ?? "Nobody described it when the investigation was started."}
        </p>
      </div>
    </section>
  );
}
