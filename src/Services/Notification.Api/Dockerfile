# Build context: repository root.  docker build -f src/Services/Notification.Api/Dockerfile .
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY Directory.Build.props global.json ./
COPY src/BuildingBlocks/CourierTrack.Shared/*.csproj src/BuildingBlocks/CourierTrack.Shared/
COPY src/Services/Notification.Api/*.csproj src/Services/Notification.Api/
RUN dotnet restore src/Services/Notification.Api/Notification.Api.csproj
COPY src/ src/
RUN dotnet publish src/Services/Notification.Api/Notification.Api.csproj -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app
COPY --from=build /app .
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["dotnet", "Notification.Api.dll"]
