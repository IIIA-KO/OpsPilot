import { Status, type StatusShape } from "../../shared/components/Status";
import type { IntegrationStatus } from "./api";

const looks: Record<IntegrationStatus, { shape: StatusShape; label: string }> = {
  active: { shape: "done", label: "Working" },
  pending: { shape: "waiting", label: "Not tested" },
  error: { shape: "failed", label: "Test failed" },
  disabled: { shape: "off", label: "Disabled" },
};

export function IntegrationStatusBadge({ status }: { status: IntegrationStatus }) {
  return <Status shape={looks[status].shape}>{looks[status].label}</Status>;
}
