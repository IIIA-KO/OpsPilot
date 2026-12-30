import type { ReactNode } from "react";
import { config } from "../../config";

interface PublicPageProps {
  children: ReactNode;
  wide?: boolean;
}

export function PublicPage({ children, wide = false }: PublicPageProps) {
  return (
    <main
      className={`mx-auto grid gap-6 px-5 py-10 ${wide ? "max-w-4xl" : "max-w-sm sm:pt-24"}`}
    >
      <p className="flex items-center gap-2.5 text-[17px] font-semibold">
        <img src={`${import.meta.env.BASE_URL}favicon.svg`} alt="" className="size-7" />
        {config.appName}
      </p>
      {children}
    </main>
  );
}
