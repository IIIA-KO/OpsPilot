FROM node:26.15.1-slim AS web
WORKDIR /web
RUN npm install --global pnpm@12.30.1
COPY frontend/opspilot-web/package.json frontend/opspilot-web/pnpm-lock.yaml frontend/opspilot-web/pnpm-workspace.yaml ./
RUN pnpm install --frozen-lockfile
COPY frontend/opspilot-web/ ./
RUN pnpm build

FROM mcr.microsoft.com/dotnet/sdk:11.0.101 AS restore
WORKDIR /src
COPY .editorconfig global.json Directory.Build.props Directory.Packages.props ./
COPY src/OpsPilot.Domain/OpsPilot.Domain.csproj src/OpsPilot.Domain/
COPY src/OpsPilot.AI.Abstractions/OpsPilot.AI.Abstractions.csproj src/OpsPilot.AI.Abstractions/
COPY src/OpsPilot.AI.Anthropic/OpsPilot.AI.Anthropic.csproj src/OpsPilot.AI.Anthropic/
COPY src/OpsPilot.AI.OpenAICompatible/OpsPilot.AI.OpenAICompatible.csproj src/OpsPilot.AI.OpenAICompatible/
COPY src/OpsPilot.Integrations.Abstractions/OpsPilot.Integrations.Abstractions.csproj src/OpsPilot.Integrations.Abstractions/
COPY src/OpsPilot.Integrations.Loki/OpsPilot.Integrations.Loki.csproj src/OpsPilot.Integrations.Loki/
COPY src/OpsPilot.Integrations.Prometheus/OpsPilot.Integrations.Prometheus.csproj src/OpsPilot.Integrations.Prometheus/
COPY src/OpsPilot.Application/OpsPilot.Application.csproj src/OpsPilot.Application/
COPY src/OpsPilot.Infrastructure/OpsPilot.Infrastructure.csproj src/OpsPilot.Infrastructure/
COPY src/OpsPilot.Api/OpsPilot.Api.csproj src/OpsPilot.Api/
RUN dotnet restore src/OpsPilot.Api/OpsPilot.Api.csproj

FROM restore AS build
COPY src/ src/
RUN dotnet build src/OpsPilot.Api/OpsPilot.Api.csproj -c Release --no-restore

FROM build AS publish
RUN dotnet publish src/OpsPilot.Api/OpsPilot.Api.csproj -c Release --no-build -o /app/publish /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:11.0.1 AS final
WORKDIR /app
ENV ASPNETCORE_HTTP_PORTS=8080 \
    DOTNET_EnableDiagnostics=0
EXPOSE 8080
COPY --from=publish /app/publish .
COPY --from=web /web/dist wwwroot/
# A new named volume takes its owner from this directory.
RUN mkdir /keys && chown $APP_UID /keys && chmod 700 /keys
USER $APP_UID
ENTRYPOINT ["dotnet", "OpsPilot.Api.dll"]
