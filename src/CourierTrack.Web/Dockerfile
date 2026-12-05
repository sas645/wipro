# Build context: repository root.  docker build -f src/CourierTrack.Web/Dockerfile .
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY Directory.Build.props global.json ./
COPY src/CourierTrack.Domain/*.csproj src/CourierTrack.Domain/
COPY src/CourierTrack.Application/*.csproj src/CourierTrack.Application/
COPY src/CourierTrack.Infrastructure/*.csproj src/CourierTrack.Infrastructure/
COPY src/CourierTrack.Web/*.csproj src/CourierTrack.Web/
RUN dotnet restore src/CourierTrack.Web/CourierTrack.Web.csproj
COPY src/ src/
RUN dotnet publish src/CourierTrack.Web/CourierTrack.Web.csproj -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app
COPY --from=build /app .
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["dotnet", "CourierTrack.Web.dll"]
