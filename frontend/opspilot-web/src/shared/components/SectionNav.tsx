import { useEffect, useState } from "react";
import { useLocation } from "react-router";
import { useShowCurrent } from "../useShowCurrent";

export interface SectionLink {
  id: string;
  name: string;
  note?: string | number | undefined;
}

export interface SectionTarget {
  section: string;
}

function show(id: string) {
  const section = document.getElementById(id);
  section?.scrollIntoView();
  section?.focus({ preventScroll: true });
}

interface SectionNavProps {
  label: string;
  items: SectionLink[];
}

export function SectionNav({ label, items }: SectionNavProps) {
  const { key, state } = useLocation() as { key: string; state: SectionTarget | null };
  const target = state?.section;
  const [current, setCurrent] = useState(items[0]?.id);
  const bar = useShowCurrent(current);
  const ids = items.map((item) => item.id).join(" ");
  useEffect(() => {
    const visible = new Set<string>();
    const order = ids.split(" ");
    const covered = parseFloat(
      getComputedStyle(document.documentElement).scrollPaddingTop,
    );
    const top = 112 + (Number.isNaN(covered) ? 0 : covered);
    const observer = new IntersectionObserver(
      (entries) => {
        for (const { target, isIntersecting } of entries) {
          if (isIntersecting) {
            visible.add(target.id);
          } else {
            visible.delete(target.id);
          }
        }

        const { scrollHeight } = document.documentElement;
        const atEnd = scrollY > 0 && scrollY + innerHeight >= scrollHeight - 2;
        const first = atEnd
          ? order.at(-1)
          : (order.find((id) => visible.has(id)) ??
            (scrollY === 0 ? order[0] : undefined));
        if (first !== undefined) {
          setCurrent(first);
        }
      },
      { rootMargin: `-${String(top)}px 0px -55% 0px` },
    );
    for (const id of order) {
      const section = document.getElementById(id);
      if (section !== null) {
        observer.observe(section);
      }
    }

    return () => {
      observer.disconnect();
    };
  }, [ids]);

  useEffect(() => {
    if (target !== undefined) {
      show(target);
    }
  }, [key, target]);

  return (
    <nav
      ref={bar}
      aria-label={label}
      className="sticky top-(--page-top) z-5 -mx-5 -mt-5 flex gap-1.5 overflow-x-auto border-b border-line bg-canvas px-5 py-2.5 [scrollbar-width:none] lg:flex-wrap @min-[48rem]:top-[calc(var(--page-top)+1.25rem)] @min-[48rem]:mx-0 @min-[48rem]:mt-0 @min-[48rem]:flex-col @min-[48rem]:flex-nowrap @min-[48rem]:self-start @min-[48rem]:border-b-0 @min-[48rem]:p-0"
    >
      {items.map(({ id, name, note }) => (
        <a
          key={id}
          href={`#${id}`}
          onClick={(event) => {
            if (
              document.getElementById(id) !== null &&
              !event.metaKey &&
              !event.ctrlKey
            ) {
              // The address stays as it is, so that Back leaves the page and not the section.
              event.preventDefault();
              show(id);
            }
          }}
          aria-current={id === current ? "location" : undefined}
          className="rounded-ui border border-transparent px-2.5 py-1 text-[14px] whitespace-nowrap @min-[48rem]:whitespace-normal text-mute no-underline transition-colors duration-150 hover:bg-soft hover:text-ink aria-[current=location]:border-line aria-[current=location]:bg-panel aria-[current=location]:font-medium aria-[current=location]:text-ink"
        >
          {name}
          {note !== undefined && (
            <span className="font-normal text-mute tabular-nums"> {note}</span>
          )}
        </a>
      ))}
    </nav>
  );
}
