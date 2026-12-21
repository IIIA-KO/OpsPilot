import { render, screen } from "@testing-library/react";
import { RouterProvider } from "react-router";
import { createTestRouter } from "./router";

function renderAt(path: string) {
  render(<RouterProvider router={createTestRouter([path])} />);
}

describe("AppLayout and routes", () => {
  it("renders landmarks, skip link and the home page", () => {
    renderAt("/");

    expect(screen.getByRole("banner")).toBeInTheDocument();
    expect(screen.getByRole("navigation", { name: "Primary" })).toBeInTheDocument();
    expect(screen.getByRole("main")).toBeInTheDocument();
    expect(screen.getByRole("link", { name: "Skip to main content" })).toHaveAttribute(
      "href",
      "#main-content",
    );
    expect(
      screen.getByRole("heading", { level: 1, name: "OpsPilot" }),
    ).toBeInTheDocument();
  });

  it("renders the not-found page for unknown routes inside the layout", () => {
    renderAt("/does-not-exist");

    expect(screen.getByRole("heading", { name: "Page not found" })).toBeInTheDocument();
    expect(screen.getByRole("main")).toBeInTheDocument();
  });
});
