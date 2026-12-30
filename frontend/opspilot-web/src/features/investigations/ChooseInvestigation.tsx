import { Link } from "react-router";
import { ButtonLink } from "../../shared/components/Button";
import { usePageTitle } from "../../shared/usePageTitle";
import { useWorkspace } from "../workspaces/workspace";

export function ChooseInvestigation() {
  usePageTitle("Investigations");
  const { path, canInvestigate, demo } = useWorkspace();

  return (
    <div className="grid max-w-[60ch] justify-items-start gap-3 p-5">
      <h2 className="text-lg font-semibold">What went wrong, and when?</h2>
      {demo ? (
        <p>
          Choose an investigation from the list, or start an incident on the{" "}
          <Link to={`${path}/demo`}>Demo page</Link> and investigate it.
        </p>
      ) : (
        <p>
          Give OpsPilot a time range. It reads the metrics and logs of that time from your
          own systems, and the AI you connected explains what most likely happened, with
          the evidence next to every claim.
        </p>
      )}
      {canInvestigate && (
        <ButtonLink to={`${path}/investigations/new`} look="primary">
          Start an investigation
        </ButtonLink>
      )}
    </div>
  );
}
