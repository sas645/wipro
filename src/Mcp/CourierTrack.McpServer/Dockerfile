# Build context: repository root.  docker build -f src/Mcp/CourierTrack.McpServer/Dockerfile .
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY Directory.Build.props global.json ./
COPY src/Mcp/CourierTrack.McpServer/*.csproj src/Mcp/CourierTrack.McpServer/
RUN dotnet restore src/Mcp/CourierTrack.McpServer/CourierTrack.McpServer.csproj
COPY src/Mcp/ src/Mcp/
RUN dotnet publish src/Mcp/CourierTrack.McpServer/CourierTrack.McpServer.csproj -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app
COPY --from=build /app .
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["dotnet", "CourierTrack.McpServer.dll"]
