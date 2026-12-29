import { Dialog } from "@base-ui/react/dialog";
import { Menu as MenuIcon, X } from "lucide-react";
import { useState, type ReactNode } from "react";
import { useLocation } from "react-router";

const button =
  "grid size-11 place-items-center rounded-ui text-white hover:bg-white/15 focus-visible:outline-white";

export function PhoneMenu({ children }: { children: ReactNode }) {
  const { pathname } = useLocation();
  // Open for one page only, so that following a link closes the menu.
  const [openAt, setOpenAt] = useState<string>();

  return (
    <Dialog.Root
      open={openAt === pathname}
      onOpenChange={(open) => {
        setOpenAt(open ? pathname : undefined);
      }}
    >
      <Dialog.Trigger aria-label="Open the menu" className={button}>
        <MenuIcon size={22} aria-hidden="true" />
      </Dialog.Trigger>
      <Dialog.Portal>
        <Dialog.Backdrop className="fixed inset-0 z-20 bg-black/50 md:hidden" />
        <Dialog.Popup
          data-menu="open"
          className="fixed inset-y-0 left-0 z-30 flex w-[min(17rem,calc(100vw-3rem))] flex-col overflow-y-auto bg-rail p-2 md:hidden"
        >
          <Dialog.Title className="sr-only">Menu</Dialog.Title>
          <Dialog.Close
            aria-label="Close the menu"
            className={`${button} absolute top-2 right-2 z-1`}
          >
            <X size={22} aria-hidden="true" />
          </Dialog.Close>
          <nav
            aria-label="Menu"
            className="flex-1"
            onClickCapture={(event) => {
              // A link to the page that is open already does not change the address.
              const link = (event.target as Element).closest("a");
              if (link?.pathname === pathname) {
                setOpenAt(undefined);
              }
            }}
          >
            {children}
          </nav>
        </Dialog.Popup>
      </Dialog.Portal>
    </Dialog.Root>
  );
}
