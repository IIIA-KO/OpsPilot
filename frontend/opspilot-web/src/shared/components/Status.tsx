export type StatusShape = "done" | "failed" | "running" | "waiting" | "off";

const shapes: Record<StatusShape, string> = {
  done: "rounded-full bg-good",
  failed: "rotate-45 bg-bad",
  running: "rounded-full border-2 border-accent motion-safe:animate-pulse",
  waiting: "rounded-full border-2 border-dashed border-mute",
  off: "h-0.5 bg-mute",
};

interface StatusProps {
  shape: StatusShape;
  children: string;
}

export function Status({ shape, children }: StatusProps) {
  return (
    <span className="inline-flex items-center gap-2 font-medium whitespace-nowrap">
      <span aria-hidden="true" className={`size-2.5 shrink-0 ${shapes[shape]}`} />
      {children}
    </span>
  );
}
