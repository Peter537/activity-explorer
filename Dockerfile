FROM mcr.microsoft.com/dotnet/sdk:10.0.405@sha256:75e4e163eab3277548a21815b44d3ac4aef3ecfd86150ab7543ba9074555dc2e AS build
ENV DOTNET_ADD_GLOBAL_TOOLS_TO_PATH=0
WORKDIR /source

COPY . .
RUN dotnet restore src/ActivityExplorer.Web/ActivityExplorer.Web.csproj --locked-mode

RUN dotnet publish src/ActivityExplorer.Web/ActivityExplorer.Web.csproj \
    --configuration Release \
    --no-restore \
    --output /app/publish \
    -p:UseAppHost=false \
    -p:Version=0.1.0

FROM mcr.microsoft.com/dotnet/aspnet:10.0.16@sha256:48d998547a4ababd526e52f9d11420393ca8671648025978813ec7f46feae8b4 AS final
LABEL org.opencontainers.image.title="Activity Explorer" \
      org.opencontainers.image.description="Local, file-first activity analytics" \
      org.opencontainers.image.version="0.1.0" \
      org.opencontainers.image.source="https://github.com/Peter537/activity-explorer" \
      org.opencontainers.image.licenses="MIT AND LicenseRef-Garmin-FIT-Protocol"

WORKDIR /app
ENV Urls=http://0.0.0.0:8342 \
    ASPNETCORE_HTTP_PORTS= \
    ACTIVITY_EXPLORER_DATA=/data \
    DOTNET_EnableDiagnostics=0
RUN mkdir /data && chown -R $APP_UID:$APP_UID /data
USER $APP_UID
EXPOSE 8342
VOLUME ["/data"]
COPY --from=build --chown=$APP_UID:$APP_UID /app/publish .
ENTRYPOINT ["dotnet", "ActivityExplorer.Web.dll"]
