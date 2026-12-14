# Build context is the repository root:
#   docker build -f LamprosInsights.Api/Dockerfile .
FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
ARG BUILD_CONFIGURATION=Release
WORKDIR /src

# Restore first so the layer is cached until a csproj changes.
COPY LamprosInsights.Api/LamprosInsights.Api.csproj LamprosInsights.Api/
COPY LamprosInsights.Application/LamprosInsights.Application.csproj LamprosInsights.Application/
COPY LamprosInsights.Domain/LamprosInsights.Domain.csproj LamprosInsights.Domain/
COPY LamprosInsights.Infrastructure/LamprosInsights.Infrastructure.csproj LamprosInsights.Infrastructure/
RUN dotnet restore LamprosInsights.Api/LamprosInsights.Api.csproj

COPY LamprosInsights.Api/ LamprosInsights.Api/
COPY LamprosInsights.Application/ LamprosInsights.Application/
COPY LamprosInsights.Domain/ LamprosInsights.Domain/
COPY LamprosInsights.Infrastructure/ LamprosInsights.Infrastructure/
RUN dotnet publish LamprosInsights.Api/LamprosInsights.Api.csproj -c $BUILD_CONFIGURATION -o /app/publish --no-restore /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS final
WORKDIR /app
COPY --from=build /app/publish .
USER app
EXPOSE 8080
ENTRYPOINT ["dotnet", "LamprosInsights.Api.dll"]
