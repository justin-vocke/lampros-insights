# Build context is the repository root:
#   docker build -f LamprosInsights.Worker/Dockerfile .
FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
ARG BUILD_CONFIGURATION=Release
WORKDIR /src

# Restore first so the layer is cached until a csproj changes.
COPY LamprosInsights.Worker/LamprosInsights.Worker.csproj LamprosInsights.Worker/
COPY LamprosInsights.Application/LamprosInsights.Application.csproj LamprosInsights.Application/
COPY LamprosInsights.Domain/LamprosInsights.Domain.csproj LamprosInsights.Domain/
COPY LamprosInsights.Contracts/LamprosInsights.Contracts.csproj LamprosInsights.Contracts/
COPY LamprosInsights.Infrastructure/LamprosInsights.Infrastructure.csproj LamprosInsights.Infrastructure/
RUN dotnet restore LamprosInsights.Worker/LamprosInsights.Worker.csproj

COPY LamprosInsights.Worker/ LamprosInsights.Worker/
COPY LamprosInsights.Application/ LamprosInsights.Application/
COPY LamprosInsights.Domain/ LamprosInsights.Domain/
COPY LamprosInsights.Contracts/ LamprosInsights.Contracts/
COPY LamprosInsights.Infrastructure/ LamprosInsights.Infrastructure/
RUN dotnet publish LamprosInsights.Worker/LamprosInsights.Worker.csproj -c $BUILD_CONFIGURATION -o /app/publish --no-restore /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/runtime:8.0 AS final
WORKDIR /app
COPY --from=build /app/publish .
USER app
ENTRYPOINT ["dotnet", "LamprosInsights.Worker.dll"]
