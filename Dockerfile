FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build

WORKDIR /src

COPY global.json ./

COPY src/StockSync.Domain/StockSync.Domain.csproj src/StockSync.Domain/
COPY src/StockSync.Application/StockSync.Application.csproj src/StockSync.Application/
COPY src/StockSync.Infrastructure/StockSync.Infrastructure.csproj src/StockSync.Infrastructure/
COPY src/StockSync.Persistence/StockSync.Persistence.csproj src/StockSync.Persistence/
COPY src/StockSync.API/StockSync.API.csproj src/StockSync.API/

RUN dotnet restore src/StockSync.API/StockSync.API.csproj

COPY src/ src/

RUN dotnet publish src/StockSync.API/StockSync.API.csproj \
    --configuration Release \
    --output /out \
    --no-restore \
    /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime

USER root

WORKDIR /app

COPY --from=build /out/ ./

RUN mkdir -p /app/exchange /app/data /app/logs \
    && touch /app/data/.keep /app/logs/.keep \
    && chown -R app:app /app/data /app/logs

USER app

ENV ASPNETCORE_URLS=http://+:8080

EXPOSE 8080

ENTRYPOINT ["dotnet", "StockSync.API.dll"]