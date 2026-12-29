import "@testing-library/jest-dom/vitest";
import { bindAccount } from "../shared/api/client";

class NoIntersections {
  observe = vi.fn();
  disconnect = vi.fn();
}

beforeEach(() => {
  vi.stubGlobal("IntersectionObserver", NoIntersections);
  vi.stubGlobal("matchMedia", () => ({ matches: false, addEventListener: vi.fn() }));
  vi.stubGlobal("scrollTo", vi.fn());
  Element.prototype.scrollIntoView = vi.fn();
  bindAccount(null);
});

afterEach(() => {
  vi.unstubAllGlobals();
  localStorage.clear();
});
