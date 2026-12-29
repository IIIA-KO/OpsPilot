import type { Rating } from "./api";

const levels: Record<Rating, number> = { Low: 1, Medium: 2, High: 3 };

export function Confidence({ value }: { value: Rating }) {
  return (
    <span className="inline-flex items-baseline gap-2 whitespace-nowrap">
      <span aria-hidden="true" className="flex items-end gap-0.5">
        {[1, 2, 3].map((bar) => (
          <span
            key={bar}
            className={`w-1.5 rounded-t-[1px] ${bar <= levels[value] ? "bg-accent" : "bg-mute/35"}`}
            style={{ height: `${String(bar * 4 + 2)}px` }}
          />
        ))}
      </span>
      {value} confidence
    </span>
  );
}
