# API image (GameOver.Host). Design: docs/superpowers/specs/2026-12-03-container-images-design.md
# Build from the repository root: docker buildx build -f deploy/docker/api.Dockerfile .
# Base images are pinned by multi-arch index digest; the tag is named in the comment above each FROM.

# mcr.microsoft.com/dotnet/sdk:11.0
FROM --platform=$BUILDPLATFORM mcr.microsoft.com/dotnet/sdk:11.0@sha256:df45bb838cf806ad4436aac1bf2246187824dd6b87c7c6d08b35238a33a57112 AS build
ARG TARGETARCH
WORKDIR /source
# .editorconfig is part of the build: analyzer severities and generated_code for migrations live there.
COPY src/.editorconfig src/global.json src/nuget.config src/Directory.Build.props src/Directory.Packages.props src/
COPY src/server/ src/server/
COPY src/shared/ src/shared/
# The .NET workspace is src/ (ADR-0021): global.json is found from the working directory.
WORKDIR /source/src
# Cross-publish on the build platform for the target architecture, so arm64 needs no emulation.
# OpenAPI generation runs the built app, which fails for a foreign architecture; the image does not need the document.
RUN --mount=type=cache,target=/root/.nuget/packages \
    dotnet publish server/host/GameOver.Host/GameOver.Host.csproj \
    -c Release -a $TARGETARCH --no-self-contained -p:UseAppHost=false -p:OpenApiGenerateDocuments=false -o /app

# mcr.microsoft.com/dotnet/aspnet:11.0-resolute-chiseled-extra
# Chiseled: no shell, no package manager. The -extra variant adds ICU and tzdata, which the host needs
# (no invariant globalization; family time zones).
FROM mcr.microsoft.com/dotnet/aspnet:11.0-resolute-chiseled-extra@sha256:7155f29d8f7a7e45497d1b47ff8ea880919f1a8879d02368cd63bec71ef8d5f0
WORKDIR /app
COPY --from=build /app .
USER $APP_UID
ENTRYPOINT ["dotnet", "GameOver.Host.dll"]
