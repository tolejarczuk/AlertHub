FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY global.json Directory.Build.props AlertHub.slnx ./
COPY src/AlertHub.Core/AlertHub.Core.csproj src/AlertHub.Core/
COPY src/AlertHub.Infrastructure/AlertHub.Infrastructure.csproj src/AlertHub.Infrastructure/
COPY src/AlertHub.Api/AlertHub.Api.csproj src/AlertHub.Api/
COPY src/AlertHub.Worker/AlertHub.Worker.csproj src/AlertHub.Worker/
COPY src/AlertHub.Probes/AlertHub.Probes.csproj src/AlertHub.Probes/
COPY tests/AlertHub.Tests/AlertHub.Tests.csproj tests/AlertHub.Tests/

RUN dotnet restore AlertHub.slnx

COPY . .

RUN dotnet publish src/AlertHub.Api/AlertHub.Api.csproj -c Release -o /out/api --no-restore
RUN dotnet publish src/AlertHub.Worker/AlertHub.Worker.csproj -c Release -o /out/worker --no-restore
RUN dotnet publish src/AlertHub.Probes/AlertHub.Probes.csproj -c Release -o /out/probes --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app

COPY --from=build /out /app
COPY config /app/config

RUN mkdir -p /app/artifacts && chown -R $APP_UID:$APP_UID /app/artifacts

ENV AlertHub__ConfigPath=/app/config
ENV AlertHub__ArtifactsPath=/app/artifacts
ENV ASPNETCORE_URLS=http://+:8080

USER $APP_UID

ENTRYPOINT ["dotnet"]
CMD ["api/AlertHub.Api.dll"]
