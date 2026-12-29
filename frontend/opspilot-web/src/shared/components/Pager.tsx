import { ChevronLeft, ChevronRight } from "lucide-react";

interface PagerProps {
  page: number;
  pageSize: number;
  totalCount: number;
  onChange: (page: string | null) => void;
}

export const pageOf = (value: string | null) =>
  Math.max(1, Math.trunc(Number(value)) || 1);

const button =
  "grid size-9 place-items-center rounded-ui hover:bg-soft disabled:opacity-40 pointer-coarse:size-11";

export function Pager({ page, pageSize, totalCount, onChange }: PagerProps) {
  const pages = Math.max(1, Math.ceil(totalCount / pageSize));
  if (pages === 1 && page === 1) {
    return null;
  }

  return (
    <nav
      aria-label="Pages"
      className="flex items-center justify-between px-2 py-1.5 text-[13px] text-mute"
    >
      <button
        type="button"
        aria-label="Previous page"
        disabled={page <= 1}
        onClick={() => {
          onChange(page > 2 ? String(page - 1) : null);
        }}
        className={button}
      >
        <ChevronLeft size={18} aria-hidden="true" />
      </button>
      Page {page} of {pages}
      <button
        type="button"
        aria-label="Next page"
        disabled={page >= pages}
        onClick={() => {
          onChange(String(page + 1));
        }}
        className={button}
      >
        <ChevronRight size={18} aria-hidden="true" />
      </button>
    </nav>
  );
}
