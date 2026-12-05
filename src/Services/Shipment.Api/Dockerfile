# Build context: repository root.  docker build -f src/Services/Shipment.Api/Dockerfile .
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY Directory.Build.props global.json ./
COPY src/CourierTrack.Domain/*.csproj src/CourierTrack.Domain/
COPY src/CourierTrack.Application/*.csproj src/CourierTrack.Application/
COPY src/CourierTrack.Infrastructure/*.csproj src/CourierTrack.Infrastructure/
COPY src/BuildingBlocks/CourierTrack.Shared/*.csproj src/BuildingBlocks/CourierTrack.Shared/
COPY src/Services/Shipment.Api/*.csproj src/Services/Shipment.Api/
RUN dotnet restore src/Services/Shipment.Api/Shipment.Api.csproj
COPY src/ src/
RUN dotnet publish src/Services/Shipment.Api/Shipment.Api.csproj -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app
COPY --from=build /app .
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["dotnet", "Shipment.Api.dll"]
