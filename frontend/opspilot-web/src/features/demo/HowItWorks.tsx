import { ArrowRight } from "lucide-react";

const parts = [
  { name: "Sample shop", note: "A few services with made-up traffic" },
  { name: "Prometheus and Loki", note: "Store its metrics and logs" },
  { name: "OpsPilot", note: "Collects a limited extract and removes secrets" },
  { name: "AI model", note: "Writes an analysis that cites that extract" },
];

export function HowItWorks() {
  return (
    <section aria-labelledby="how-heading" className="grid gap-3">
      <h2 id="how-heading" className="text-lg font-semibold">
        How it works
      </h2>
      <ol className="flex flex-col items-stretch gap-1 @min-[46rem]:flex-row">
        {parts.map((part, index) => (
          <li
            key={part.name}
            className="flex flex-1 flex-col items-center gap-1 @min-[46rem]:flex-row"
          >
            {index > 0 && (
              <ArrowRight
                aria-hidden="true"
                size={18}
                className="shrink-0 rotate-90 text-mute @min-[46rem]:rotate-0"
              />
            )}
            <div className="w-full flex-1 self-stretch border border-line bg-panel px-3 py-2 text-center">
              <p className="font-medium">{part.name}</p>
              <p className="text-[13px] text-mute">{part.note}</p>
            </div>
          </li>
        ))}
      </ol>
      <p className="max-w-[68ch]">
        OpsPilot only reads. It never changes the system that it looks at.
      </p>
    </section>
  );
}
