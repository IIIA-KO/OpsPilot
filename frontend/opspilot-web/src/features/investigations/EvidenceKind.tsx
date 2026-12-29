import {
  Activity,
  CircleX,
  FileText,
  Info,
  OctagonAlert,
  Timer,
  TrendingUp,
  TriangleAlert,
  type LucideIcon,
} from "lucide-react";
import type { Evidence } from "./api";
import { signalNames } from "./format";

const looks: Partial<Record<string, readonly [LucideIcon, string]>> = {
  "Critical log": [OctagonAlert, "text-bad"],
  "Error log": [CircleX, "text-bad"],
  [signalNames["error-logs"]]: [CircleX, "text-bad"],
  "Warning log": [TriangleAlert, "text-warn"],
  "Information log": [Info, "text-mute"],
  [signalNames["error-rate"]]: [TrendingUp, "text-accent"],
  [signalNames["request-rate"]]: [Activity, "text-accent"],
  [signalNames.latency]: [Timer, "text-accent"],
};

const order = Object.keys(looks);

export const byImportance = (a: string, b: string) =>
  (order.indexOf(a) + 1 || order.length + 1) -
    (order.indexOf(b) + 1 || order.length + 1) || a.localeCompare(b);

export function KindIcon({ kind, type }: { kind: string; type?: Evidence["type"] }) {
  const [Icon, color] = looks[kind] ?? [
    type === "metric" ? Activity : FileText,
    "text-mute",
  ];

  return <Icon size={15} aria-hidden="true" className={`shrink-0 ${color}`} />;
}
