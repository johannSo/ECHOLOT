# Relay for playing ECHOLOT together over the internet. Build it from the folder "godot":
#   docker build -f relay/Dockerfile -t echolot-relay .
FROM mcr.microsoft.com/dotnet/sdk:10.0-alpine AS build
WORKDIR /src
COPY Directory.Build.props ./
COPY relay/Echolot.Relay.csproj relay/Program.cs relay/
COPY core/Crew/Net/ core/Crew/Net/
RUN dotnet publish relay -c ExportRelease -o /app

FROM mcr.microsoft.com/dotnet/runtime:10.0-alpine
WORKDIR /app
COPY --from=build /app ./
# Only a port inside the container: outside, compose.yaml binds it to 127.0.0.1.
ENV LISTEN=0.0.0.0 PORT=8080 DOTNET_gcServer=0 DOTNET_GCHeapHardLimit=0x4000000 DOTNET_EnableDiagnostics=0
EXPOSE 8080
USER $APP_UID
HEALTHCHECK --interval=30s --timeout=5s --start-period=5s CMD ["dotnet", "echolot-relay.dll", "--health"]
ENTRYPOINT ["dotnet", "echolot-relay.dll"]
