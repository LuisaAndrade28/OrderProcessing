# syntax=docker/dockerfile:1
# Imagem unica para API e Worker: o projeto publicado vem do build arg PROJECT.
ARG DOTNET_VERSION=9.0

FROM mcr.microsoft.com/dotnet/sdk:${DOTNET_VERSION} AS build
ARG PROJECT=OrderProcessing.Api
WORKDIR /src

# Restore em camada separada para aproveitar o cache.
COPY Directory.Build.props OrderProcessing.sln ./
COPY src/OrderProcessing.Core/OrderProcessing.Core.csproj src/OrderProcessing.Core/
COPY src/OrderProcessing.Infrastructure/OrderProcessing.Infrastructure.csproj src/OrderProcessing.Infrastructure/
COPY src/OrderProcessing.Api/OrderProcessing.Api.csproj src/OrderProcessing.Api/
COPY src/OrderProcessing.Worker/OrderProcessing.Worker.csproj src/OrderProcessing.Worker/
RUN dotnet restore "src/${PROJECT}/${PROJECT}.csproj"

COPY src/ src/
RUN dotnet publish "src/${PROJECT}/${PROJECT}.csproj" \
    -c Release \
    -o /app/publish \
    --no-restore \
    /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:${DOTNET_VERSION} AS runtime
ARG PROJECT=OrderProcessing.Api
WORKDIR /app

# curl e usado pelo healthcheck do docker-compose.
RUN apt-get update \
    && apt-get install -y --no-install-recommends curl \
    && rm -rf /var/lib/apt/lists/*

COPY --from=build /app/publish ./

ENV ASPNETCORE_HTTP_PORTS=8080 \
    DOTNET_gcServer=1 \
    APP_DLL=${PROJECT}.dll

EXPOSE 8080
USER app

ENTRYPOINT ["/bin/sh", "-c", "exec dotnet \"$APP_DLL\""]
