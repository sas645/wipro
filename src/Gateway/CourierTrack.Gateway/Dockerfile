# Build context: repository root.  docker build -f src/Gateway/CourierTrack.Gateway/Dockerfile .
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY Directory.Build.props global.json ./
COPY src/BuildingBlocks/CourierTrack.Shared/*.csproj src/BuildingBlocks/CourierTrack.Shared/
COPY src/Gateway/CourierTrack.Gateway/*.csproj src/Gateway/CourierTrack.Gateway/
RUN dotnet restore src/Gateway/CourierTrack.Gateway/CourierTrack.Gateway.csproj
COPY src/ src/
RUN dotnet publish src/Gateway/CourierTrack.Gateway/CourierTrack.Gateway.csproj -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app
COPY --from=build /app .
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["dotnet", "CourierTrack.Gateway.dll"]
