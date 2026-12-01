# One image for the whole app: the ASP.NET Core API serves the built Angular app from wwwroot, so production
# needs no separate web server (docs/deployment.md). Built on the developer's machine by scripts/deploy.ps1.
#
#   docker build -t quickksef:dev .

# 1. The Angular app.
FROM node:24-alpine AS web
WORKDIR /web
COPY web/package.json web/package-lock.json ./
RUN npm ci
COPY web/ ./
RUN npm run build

# 2. The API, and an EF Core migration bundle (a single executable that applies the migrations).
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY Directory.Build.props .editorconfig dotnet-tools.json ./
COPY src/ src/
RUN dotnet restore src/QuickKsef.Api/QuickKsef.Api.csproj
RUN dotnet publish src/QuickKsef.Api/QuickKsef.Api.csproj -c Release -o /app --no-restore -p:UseAppHost=false
RUN dotnet tool restore
# Building the bundle starts the app's configuration, which requires these; they're not used or stored.
RUN ConnectionStrings__Database="Host=unused;Database=unused" Jwt__SigningKey="build-time-placeholder-not-a-secret-0123456789" \
    dotnet ef migrations bundle --project src/QuickKsef.Infrastructure --startup-project src/QuickKsef.Api \
    --configuration Release --output /bundle/efbundle --force

# 3. Runtime. Ubuntu-based, not Alpine: the app needs ICU (Polish number formats) and the time zone database
# (Europe/Warsaw), and QuestPDF's native library is built for glibc.
FROM mcr.microsoft.com/dotnet/aspnet:10.0-noble AS runtime
# curl for the container health check only.
RUN apt-get update \
    && apt-get install -y --no-install-recommends curl \
    && rm -rf /var/lib/apt/lists/*
WORKDIR /app
COPY --from=build /app ./
COPY --from=build /bundle/efbundle ./efbundle
COPY --from=web /web/dist/quick-ksef-web/browser ./wwwroot
# The migration bundle is a single-file app that unpacks itself before it runs; the container's filesystem is
# read-only except /tmp (docker-compose.prod.yml), so it unpacks there.
ENV ASPNETCORE_HTTP_PORTS=8080 \
    DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=false \
    DOTNET_BUNDLE_EXTRACT_BASE_DIR=/tmp
# The image's built-in unprivileged user.
USER app
EXPOSE 8080
HEALTHCHECK --interval=30s --timeout=5s --start-period=30s --retries=3 \
    CMD curl -fsS http://localhost:8080/health || exit 1
ENTRYPOINT ["dotnet", "QuickKsef.Api.dll"]
