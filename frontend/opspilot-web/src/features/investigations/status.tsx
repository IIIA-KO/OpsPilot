import { Status, type StatusShape } from "../../shared/components/Status";
import type { InvestigationStatus } from "./api";

export const statusNames: Record<InvestigationStatus, string> = {
  pending: "Waiting",
  running: "Running",
  completed: "Completed",
  failed: "Failed",
  cancelled: "Cancelled",
};

const shapes: Record<InvestigationStatus, StatusShape> = {
  pending: "waiting",
  running: "running",
  completed: "done",
  failed: "failed",
  cancelled: "off",
};

export function InvestigationStatusBadge({ status }: { status: InvestigationStatus }) {
  return <Status shape={shapes[status]}>{statusNames[status]}</Status>;
}
