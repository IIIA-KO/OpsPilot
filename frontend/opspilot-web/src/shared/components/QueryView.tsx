import type { UseQueryResult } from "@tanstack/react-query";
import type { ReactNode } from "react";
import { messageOf } from "../api/errors";
import { Button } from "./Button";
import { Notice } from "./Notice";

interface QueryViewProps<T> {
  query: UseQueryResult<T>;
  loading: string;
  children: (data: T) => ReactNode;
}

export function QueryView<T>({ query, loading, children }: QueryViewProps<T>) {
  if (query.isPending) {
    return (
      <div role="status" className="skeleton grid gap-3 p-5">
        <span className="sr-only">{loading}</span>
        <span className="h-4 w-2/5" />
        <span className="h-4 w-4/5" />
        <span className="h-4 w-3/5" />
      </div>
    );
  }

  if (query.data === undefined) {
    return (
      <div className="grid justify-items-start gap-3 p-5">
        <Notice tone="bad">{messageOf(query.error)}</Notice>
        <Button
          busy={query.isFetching}
          onClick={() => {
            void query.refetch();
          }}
        >
          Try again
        </Button>
      </div>
    );
  }

  return (
    <>
      {query.isError && (
        <div className="p-3">
          <Notice tone="warn">This may be out of date. {messageOf(query.error)}</Notice>
        </div>
      )}
      {children(query.data)}
    </>
  );
}
