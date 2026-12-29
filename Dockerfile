# syntax=docker/dockerfile:1

# ---- build stage: full SDK, compiles and publishes the API ----
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Copy only the project files first so "dotnet restore" is cached until a dependency changes.
COPY global.json Directory.Build.props Directory.Packages.props .editorconfig ./
COPY src/Library.Api/Library.Api.csproj src/Library.Api/
COPY src/Library.Shared/Library.Shared.csproj src/Library.Shared/
COPY src/Modules/Staff/Library.Modules.Staff/Library.Modules.Staff.csproj src/Modules/Staff/Library.Modules.Staff/
COPY src/Modules/Staff/Library.Modules.Staff.Contracts/Library.Modules.Staff.Contracts.csproj src/Modules/Staff/Library.Modules.Staff.Contracts/
COPY src/Modules/Members/Library.Modules.Members/Library.Modules.Members.csproj src/Modules/Members/Library.Modules.Members/
COPY src/Modules/Members/Library.Modules.Members.Contracts/Library.Modules.Members.Contracts.csproj src/Modules/Members/Library.Modules.Members.Contracts/
COPY src/Modules/Catalog/Library.Modules.Catalog/Library.Modules.Catalog.csproj src/Modules/Catalog/Library.Modules.Catalog/
COPY src/Modules/Catalog/Library.Modules.Catalog.Contracts/Library.Modules.Catalog.Contracts.csproj src/Modules/Catalog/Library.Modules.Catalog.Contracts/
COPY src/Modules/Circulation/Library.Modules.Circulation/Library.Modules.Circulation.csproj src/Modules/Circulation/Library.Modules.Circulation/
COPY src/Modules/Acquisitions/Library.Modules.Acquisitions/Library.Modules.Acquisitions.csproj src/Modules/Acquisitions/Library.Modules.Acquisitions/
COPY src/Modules/Acquisitions/Library.Modules.Acquisitions.Contracts/Library.Modules.Acquisitions.Contracts.csproj src/Modules/Acquisitions/Library.Modules.Acquisitions.Contracts/
RUN dotnet restore src/Library.Api/Library.Api.csproj

COPY src/ src/
RUN dotnet publish src/Library.Api/Library.Api.csproj -c Release -o /app/publish --no-restore /p:UseAppHost=false

# ---- runtime stage: small ASP.NET image, no SDK, runs as non-root ----
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
ENV ASPNETCORE_HTTP_PORTS=8080 \
    Logging__Console__FormatterName=json
EXPOSE 8080
COPY --from=build /app/publish .
USER $APP_UID
ENTRYPOINT ["dotnet", "Library.Api.dll"]
