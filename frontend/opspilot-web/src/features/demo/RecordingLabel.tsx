import { Link } from "react-router";
import { dayOf } from "../../shared/components/Time";
import { useWorkspace } from "../workspaces/workspace";
import { useRecordings } from "./api";

export function RecordingLabel({ investigationId }: { investigationId: string }) {
  const { id, path, demo } = useWorkspace();
  const incident = useRecordings(id, demo)?.find(
    (item) => item.recording?.investigationId === investigationId,
  );
  if (!incident?.recording) {
    return null;
  }

  return (
    <p className="max-w-[75ch] border-l-2 border-accent pl-3 text-[14px]">
      This is a recording of the incident “{incident.name}”. {incident.recording.model}{" "}
      wrote the analysis on {dayOf(incident.recording.recordedAt)}, and nothing was
      changed since. <Link to={`${path}/demo`}>Compare it with what really happened</Link>
    </p>
  );
}
