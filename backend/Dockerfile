# Bookademic API image (ADR-0001, EN-03): multi-stage sdk:10.0 -> aspnet:10.0
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY global.json Directory.Build.props Directory.Packages.props ./
COPY src/ src/
RUN dotnet restore src/Bookademic.Api/Bookademic.Api.csproj
RUN dotnet publish src/Bookademic.Api/Bookademic.Api.csproj -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app .
ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080
# Run as the non-root "app" user of the aspnet image (SonarQube docker:S6471); port 8080 needs no root.
USER $APP_UID
ENTRYPOINT ["dotnet", "Bookademic.Api.dll"]
