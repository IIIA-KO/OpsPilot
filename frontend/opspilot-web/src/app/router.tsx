import { createBrowserRouter, type RouteObject } from "react-router";
import { AILayout } from "../features/ai/AILayout";
import { AnalysisPage } from "../features/ai/AnalysisPage";
import { NewProviderPage } from "../features/ai/NewProviderPage";
import { ProviderPage } from "../features/ai/ProviderPage";
import { InvitePage } from "../features/auth/InvitePage";
import { LoginPage } from "../features/auth/LoginPage";
import { SetupPage } from "../features/auth/SetupPage";
import { UserSettingsPage } from "../features/auth/UserSettingsPage";
import { ChooseIntegration } from "../features/integrations/ChooseIntegration";
import { IntegrationPage } from "../features/integrations/IntegrationPage";
import { IntegrationsLayout } from "../features/integrations/IntegrationsLayout";
import { NewIntegrationPage } from "../features/integrations/NewIntegrationPage";
import { ManagersOnly } from "../features/workspaces/ManagersOnly";
import { OverviewPage } from "../features/dashboard/OverviewPage";
import { WorkspacesPage } from "../features/workspaces/WorkspacesPage";
import { AppLayout } from "./layouts/AppLayout";
import { WorkspaceLayout } from "./layouts/WorkspaceLayout";
import { ErrorPage } from "./pages/ErrorPage";
import { HomeRedirect } from "./pages/HomeRedirect";
import { NotFoundPage } from "./pages/NotFoundPage";
import { RequireSession } from "./RequireSession";

const investigations = () => import("../features/investigations/pages");

const workspacePages = () => import("../features/workspaces/pages");

export const routes: RouteObject[] = [
  {
    errorElement: <ErrorPage />,
    hydrateFallbackElement: <></>,
    children: [
      { path: "/login", element: <LoginPage /> },
      { path: "/setup", element: <SetupPage /> },
      { path: "/invite", element: <InvitePage /> },
      {
        element: <RequireSession />,
        children: [
          {
            element: <AppLayout />,
            children: [
              { path: "/", element: <HomeRedirect /> },
              { path: "/settings", element: <UserSettingsPage /> },
              { path: "/workspaces", element: <WorkspacesPage /> },
              {
                path: "/workspaces/:workspaceId",
                element: <WorkspaceLayout />,
                children: [
                  { index: true, element: <OverviewPage /> },
                  {
                    path: "demo",
                    lazy: async () => ({
                      Component: (await import("./pages/DemoRoute")).DemoRoute,
                    }),
                  },
                  {
                    path: "investigations",
                    lazy: async () => ({
                      Component: (await investigations()).InvestigationsLayout,
                    }),
                    children: [
                      {
                        index: true,
                        lazy: async () => ({
                          Component: (await investigations()).ChooseInvestigation,
                        }),
                      },
                      {
                        path: "new",
                        lazy: async () => ({
                          Component: (await investigations()).NewInvestigationPage,
                        }),
                      },
                      {
                        path: ":investigationId",
                        lazy: async () => ({
                          Component: (await investigations()).InvestigationPage,
                        }),
                        children: [
                          {
                            index: true,
                            lazy: async () => ({
                              Component: (await investigations()).AnalysisView,
                            }),
                          },
                          {
                            path: "evidence",
                            lazy: async () => ({
                              Component: (await investigations()).EvidenceView,
                            }),
                          },
                          {
                            path: "rca",
                            lazy: async () => ({
                              Component: (await investigations()).RcaView,
                            }),
                          },
                          {
                            path: "ai",
                            lazy: async () => ({
                              Component: (await investigations()).AIView,
                            }),
                          },
                        ],
                      },
                    ],
                  },
                  {
                    path: "integrations",
                    element: <IntegrationsLayout />,
                    children: [
                      {
                        index: true,
                        element: <ChooseIntegration />,
                      },
                      {
                        element: <ManagersOnly />,
                        children: [
                          { path: "new", element: <NewIntegrationPage /> },
                          { path: ":integrationId", element: <IntegrationPage /> },
                        ],
                      },
                    ],
                  },
                  {
                    path: "ai-settings",
                    element: <AILayout />,
                    children: [
                      { index: true, element: <AnalysisPage /> },
                      { path: "analysis", element: <AnalysisPage /> },
                      {
                        element: <ManagersOnly />,
                        children: [
                          { path: "providers/new", element: <NewProviderPage /> },
                          { path: "providers/:providerId", element: <ProviderPage /> },
                        ],
                      },
                    ],
                  },
                  {
                    element: <ManagersOnly />,
                    children: [
                      {
                        path: "people",
                        lazy: async () => ({
                          Component: (await workspacePages()).PeoplePage,
                        }),
                      },
                      {
                        path: "events",
                        lazy: async () => ({
                          Component: (await workspacePages()).EventsPage,
                        }),
                      },
                      {
                        path: "settings",
                        lazy: async () => ({
                          Component: (await workspacePages()).WorkspaceSettingsPage,
                        }),
                      },
                    ],
                  },
                  { path: "*", element: <NotFoundPage /> },
                ],
              },
              { path: "*", element: <NotFoundPage /> },
            ],
          },
        ],
      },
    ],
  },
];

export const createAppRouter = () => createBrowserRouter(routes);
