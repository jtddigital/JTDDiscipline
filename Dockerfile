# Discipline: Home Assistant app image [HA-02, HA-03].
# Built by .github/workflows/build.yaml with the HA builder actions (BuildKit, one image per arch).
# Local check:  docker buildx build --platform linux/arm64 -t discipline:dev .

ARG BUILD_FROM=ghcr.io/home-assistant/base:3.23

# --- Build: runs natively on the build machine and cross-compiles for the target arch ---
FROM --platform=$BUILDPLATFORM mcr.microsoft.com/dotnet/sdk:10.0 AS build
ARG TARGETARCH
ARG BUILD_VERSION=0.0.0-dev
WORKDIR /src
RUN \
    if [ -z "${TARGETARCH}" ]; then \
        echo "TARGETARCH is not set, please use Docker BuildKit for the build." && exit 1; \
    fi \
    && case "${TARGETARCH}" in \
        amd64) echo linux-musl-x64 ;; \
        arm64) echo linux-musl-arm64 ;; \
        *) echo "Unsupported TARGETARCH: ${TARGETARCH}" >&2 && exit 1 ;; \
    esac > /rid
COPY src/Discipline.Core/Discipline.Core.csproj src/Discipline.Core/
COPY src/Discipline.Web/Discipline.Web.csproj src/Discipline.Web/
RUN dotnet restore src/Discipline.Web/Discipline.Web.csproj -r "$(cat /rid)" -p:PublishReadyToRun=true
COPY src/ src/
RUN dotnet publish src/Discipline.Web/Discipline.Web.csproj --no-restore -c Release -r "$(cat /rid)" \
        --self-contained -p:PublishReadyToRun=true -p:Version="${BUILD_VERSION}" -o /app \
    && rm -f /app/*.pdb

# --- Runtime: Home Assistant Alpine base ---
FROM ${BUILD_FROM}
RUN apk add --no-cache libstdc++ libgcc tzdata
WORKDIR /app
COPY --from=build /app ./

# Plain HTTP on the ingress port, data in /data, connections only from ingress [HA-04, HA-05, HA-07, HA-08].
ENV ASPNETCORE_URLS=http://0.0.0.0:8099 \
    ASPNETCORE_ENVIRONMENT=Production \
    DISCIPLINE_DATA_DIR=/data \
    Discipline__RestrictToIngress=true \
    DOTNET_gcServer=0 \
    DOTNET_GCConserveMemory=5

# A single process, logging to stdout [HA-13]. No s6 services to supervise, so run it directly.
ENTRYPOINT ["/app/Discipline.Web"]
CMD []

LABEL \
    io.hass.type="app" \
    io.hass.name="Discipline" \
    io.hass.description="Workout planner and tracker with auto-progressing programs." \
    io.hass.url="https://github.com/jtddigital/JTDDiscipline" \
    org.opencontainers.image.title="Home Assistant App: Discipline" \
    org.opencontainers.image.description="Workout planner and tracker with auto-progressing programs." \
    org.opencontainers.image.source="https://github.com/jtddigital/JTDDiscipline"
