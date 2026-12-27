FROM mcr.microsoft.com/dotnet/sdk:11.0.101 AS build
WORKDIR /src
COPY .editorconfig global.json Directory.Build.props Directory.Packages.props ./
COPY deploy/demo/telemetry/ deploy/demo/telemetry/
RUN dotnet publish deploy/demo/telemetry/OpsPilot.DemoTelemetry.csproj -c Release -o /app/publish /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:11.0.1 AS final
WORKDIR /app
ENV ASPNETCORE_HTTP_PORTS=8080 \
    DOTNET_EnableDiagnostics=0
EXPOSE 8080
COPY --from=build /app/publish .
USER $APP_UID
ENTRYPOINT ["dotnet", "OpsPilot.DemoTelemetry.dll"]
