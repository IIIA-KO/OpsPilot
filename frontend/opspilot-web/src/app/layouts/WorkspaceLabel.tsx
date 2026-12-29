const letter = (name: string) => (/\S/u.exec(name)?.[0] ?? "?").toUpperCase();

export function Badge({ name }: { name: string }) {
  return (
    <span
      aria-hidden="true"
      className="grid size-7 shrink-0 place-items-center rounded-ui border border-white/30 text-[13px] font-semibold text-white"
    >
      {letter(name)}
    </span>
  );
}

export function Names({ name, note }: { name: string; note: string }) {
  return (
    <span className="hidden min-w-0 flex-1 text-left leading-tight named:block">
      <span className="block truncate font-medium text-white">{name}</span>
      <span className="block text-[13px] text-white/75">{note}</span>
    </span>
  );
}
