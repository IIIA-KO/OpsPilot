function address(name: "SITE_URL" | "SOURCE_URL"): string | undefined {
  const value = process.env[name];
  if (value === undefined || value === "") {
    return undefined;
  }

  const url = URL.canParse(value) ? new URL(value) : undefined;
  if (
    url?.protocol !== "https:" ||
    `${url.username}${url.password}${url.search}${url.hash}` !== ""
  ) {
    throw new Error(
      `${name} must be a full address that starts with https://, without a password, ? or #.`,
    );
  }

  return value.replace(/\/$/, "");
}

export const siteUrl = address("SITE_URL");
// GitHub Pages serves a project from a folder: https://name.github.io/project/
export const base = `${new URL(siteUrl ?? "https://localhost").pathname.replace(/\/$/, "")}/`;
export const sourceUrl = address("SOURCE_URL");
