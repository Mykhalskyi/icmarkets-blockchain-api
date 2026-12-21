# syntax=docker/dockerfile:1
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# restore first, so that this layer is cached until a project file changes
COPY src/ICMarkets.Api/*.csproj src/ICMarkets.Api/
RUN dotnet restore src/ICMarkets.Api/ICMarkets.Api.csproj

COPY src/ src/
RUN dotnet publish src/ICMarkets.Api/ICMarkets.Api.csproj -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app

# the SQLite file lives on a volume so that history survives container restarts
RUN mkdir /data && chown $APP_UID /data
ENV ASPNETCORE_HTTP_PORTS=8080 \
    ConnectionStrings__Default="Data Source=/data/blockchain.db"
VOLUME /data
EXPOSE 8080

COPY --from=build /app/publish .
USER $APP_UID
ENTRYPOINT ["dotnet", "ICMarkets.Api.dll"]
