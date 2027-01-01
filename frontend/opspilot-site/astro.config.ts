import starlight from "@astrojs/starlight";
import { defineConfig } from "astro/config";
import starlightLinksValidator from "starlight-links-validator";
import { demo } from "./src/demo";
import { base, siteUrl } from "./src/settings";

export default defineConfig({
  ...(siteUrl === undefined ? {} : { site: new URL(siteUrl).origin }),
  base,
  trailingSlash: "always",
  integrations: [
    demo,
    starlight({
      title: "OpsPilot",
      description: "How to install and use OpsPilot.",
      logo: { src: "./public/favicon.svg", alt: "" },
      expressiveCode: { defaultProps: { wrap: true } },
      customCss: ["./src/styles/fonts.css", "./src/styles/docs.css"],
      components: {
        Header: "./src/components/DocsHeader.astro",
        MobileMenuFooter: "./src/components/Nothing.astro",
      },
      // It knows only links with the folder, which src/demo.ts adds after the build. e2e/ checks those.
      plugins:
        base === "/"
          ? [
              starlightLinksValidator({
                errorOnLocalLinks: false,
                exclude: ["/demo/", "/demo/**"],
              }),
            ]
          : [],
      sidebar: [
        {
          label: "Start",
          items: [
            "docs",
            "docs/choose",
            { label: "Open the demo", link: "/demo/" },
            "docs/demo",
            "docs/install",
            "docs/first-investigation",
          ],
        },
        {
          label: "Use",
          items: [
            "docs/data-sources",
            "docs/ai-providers",
            "docs/investigations",
            "docs/rca-documents",
            "docs/people",
          ],
        },
        {
          label: "Run",
          items: [
            "docs/production",
            "docs/configuration",
            "docs/backup",
            "docs/security",
            "docs/troubleshooting",
          ],
        },
        { label: "Automate", items: ["docs/api"] },
      ],
    }),
  ],
});
