// First, because the app reads the theme as soon as it is imported.
import "./theme";
import { StrictMode } from "react";
import { createRoot } from "react-dom/client";
import { createBrowserRouter } from "react-router";
import { App } from "../src/app/App";
import { createQueryClient } from "../src/app/queryClient";
import { routes } from "../src/app/router";
import { setTheme, startTheme } from "../src/shared/theme/theme";
import "../src/styles/index.css";
import "./header.css";
import "./demo.css";
import { answerFromRecordings } from "./api";

const container = document.getElementById("root");
if (!container) {
  throw new Error("Root element #root not found");
}

const basename = import.meta.env.BASE_URL.replace(/\/$/, "");
// Static hosts add a slash to the address of a folder, and the app compares addresses without one.
const { pathname, search, hash } = location;
if (pathname.endsWith("/")) {
  history.replaceState(null, "", pathname.replace(/\/+$/, "") + search + hash);
}

answerFromRecordings();
startTheme();

const page = document.documentElement;
const themeButton = document.querySelector(".site-theme");
const showTheme = () => {
  themeButton?.setAttribute("aria-pressed", String(page.dataset.theme === "dark"));
};
themeButton?.addEventListener("click", () => {
  setTheme(page.dataset.theme === "dark" ? "light" : "dark");
});
new MutationObserver(showTheme).observe(page, { attributeFilter: ["data-theme"] });
showTheme();

createRoot(container).render(
  <StrictMode>
    <App
      client={createQueryClient()}
      router={createBrowserRouter(routes, { basename })}
    />
  </StrictMode>,
);
