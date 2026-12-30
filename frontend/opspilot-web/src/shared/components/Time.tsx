const format = new Intl.DateTimeFormat(undefined, {
  dateStyle: "medium",
  timeStyle: "short",
});

export function Time({ value }: { value: string }) {
  return <time dateTime={value}>{format.format(new Date(value))}</time>;
}

const day = new Intl.DateTimeFormat(undefined, { dateStyle: "full" });
const timeOfDay = new Intl.DateTimeFormat(undefined, { timeStyle: "short" });

export const dayOf = (value: string) => day.format(new Date(value));

export function TimeOfDay({ value }: { value: string }) {
  return (
    <time dateTime={value} title={format.format(new Date(value))}>
      {timeOfDay.format(new Date(value))}
    </time>
  );
}

const utcDay = new Intl.DateTimeFormat(undefined, {
  dateStyle: "medium",
  timeZone: "UTC",
});
const utcTime = new Intl.DateTimeFormat("en-GB", {
  timeStyle: "medium",
  timeZone: "UTC",
});

export const clockOf = (value: string) => utcTime.format(new Date(value));

// The AI writes UTC, so everything that belongs to an incident is shown in UTC as well.
export function UtcRange({ from, to }: { from: string; to: string }) {
  const sameDay = from.slice(0, 10) === to.slice(0, 10);

  return (
    <>
      <time dateTime={from}>
        {utcDay.format(new Date(from))}, {clockOf(from).slice(0, 5)}
      </time>{" "}
      to{" "}
      <time dateTime={to}>
        {!sameDay && `${utcDay.format(new Date(to))}, `}
        {clockOf(to).slice(0, 5)}
      </time>{" "}
      UTC
    </>
  );
}

export function Clock({ value }: { value: string }) {
  return (
    <time dateTime={value} title={`${utcDay.format(new Date(value))}, UTC`}>
      {clockOf(value)}
    </time>
  );
}
