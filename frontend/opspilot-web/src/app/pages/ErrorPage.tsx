import { Button } from "../../shared/components/Button";

export function ErrorPage() {
  return (
    <main className="grid max-w-lg justify-items-start gap-3 p-5">
      <h1 className="text-xl font-semibold">This page stopped working</h1>
      <p>
        An error in the page itself, not in your data. Loading it again usually helps.
      </p>
      <Button
        look="primary"
        onClick={() => {
          window.location.reload();
        }}
      >
        Load the page again
      </Button>
    </main>
  );
}
