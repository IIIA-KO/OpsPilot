import type { ReactNode } from "react";

type Tone = "info" | "good" | "warn" | "bad";

const tones: Record<Tone, string> = {
  info: "border-line bg-soft",
  good: "border-good bg-panel",
  warn: "border-warn bg-panel",
  bad: "border-bad bg-bad-soft",
};

interface NoticeProps {
  tone: Tone;
  children: ReactNode;
}

export function Notice({ tone, children }: NoticeProps) {
  return (
    <div
      role={tone === "bad" ? "alert" : "status"}
      className={`rounded-ui border px-3.5 py-2.5 ${tones[tone]}`}
    >
      {children}
    </div>
  );
}
