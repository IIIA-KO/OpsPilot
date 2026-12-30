export interface InvestigationList {
  items: { title: string; status: string }[];
  page: number;
  pageSize: number;
  totalCount: number;
}

// Follows the list of the API. The items are already in its order, newest first.
export function filterInvestigations(
  all: InvestigationList,
  params: URLSearchParams,
): InvestigationList {
  const search = (params.get("search") ?? "").toLowerCase();
  const status = params.get("status");
  const page = Number(params.get("page") ?? 1);
  const pageSize = Number(params.get("pageSize") ?? 20);
  const found = all.items.filter(
    (item) =>
      item.title.toLowerCase().includes(search) &&
      (status === null || item.status === status),
  );

  return {
    items: found.slice((page - 1) * pageSize, page * pageSize),
    page,
    pageSize,
    totalCount: found.length,
  };
}
