import { useAccount } from "../../features/auth/session";
import { DemoPage } from "../../features/demo/DemoPage";
import { NotFoundPage } from "./NotFoundPage";

export function DemoRoute() {
  return useAccount().demo ? <DemoPage /> : <NotFoundPage />;
}
