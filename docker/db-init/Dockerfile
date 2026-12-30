# One-shot database initializer. Build context is the repository root:
#   docker build -f docker/db-init/Dockerfile .
FROM mcr.microsoft.com/dotnet/sdk:8.0 AS migrations
WORKDIR /src
ENV DOTNET_CLI_TELEMETRY_OPTOUT=1 \
    DOTNET_NOLOGO=1 \
    PATH="${PATH}:/root/.dotnet/tools"
RUN dotnet tool install --global dotnet-ef --version "8.*"

COPY LamprosInsights.Api/ LamprosInsights.Api/
COPY LamprosInsights.Application/ LamprosInsights.Application/
COPY LamprosInsights.Domain/ LamprosInsights.Domain/
COPY LamprosInsights.Contracts/ LamprosInsights.Contracts/
COPY LamprosInsights.Infrastructure/ LamprosInsights.Infrastructure/

# The design-time host needs a connection string to construct the DbContext.
# Dummy values, build stage only: the script is generated without connecting
# to any database and none of these values reach the final image.
RUN ConnectionStrings__DefaultConnection="Server=localhost;Database=Dummy;User ID=dummy;Password=dummy;TrustServerCertificate=True;" \
    ConnectionStrings__AnalyticsReadOnly="Server=localhost;Database=Dummy;User ID=dummy;Password=dummy;TrustServerCertificate=True;" \
    OpenAI__ApiKey="dummy" \
    dotnet ef migrations script --idempotent \
      --project LamprosInsights.Infrastructure \
      --startup-project LamprosInsights.Api \
      -o /out/migrations.sql

# mssql/server image is used only for its bundled sqlcmd.
FROM mcr.microsoft.com/mssql/server:2022-latest AS final
USER root
WORKDIR /init
COPY --from=migrations /out/migrations.sql ./migrations.sql
COPY LamprosInsights.Infrastructure/Persistence/Scripts/create-readonly-principal.sql ./create-readonly-principal.sql
COPY LamprosInsights.Infrastructure/Persistence/Scripts/create-app-principal.sql ./create-app-principal.sql
COPY LamprosInsights.Infrastructure/Persistence/Seed/seed.sql ./seed.sql
COPY docker/db-init/init.sh ./init.sh
USER mssql
ENTRYPOINT ["bash", "/init/init.sh"]
