
# Stage 1: Build the application
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build

WORKDIR /source

COPY src/FanVerse.Domain/FanVerse.Domain.csproj src/FanVerse.Domain/
COPY src/FanVerse.Application/FanVerse.Application.csproj src/FanVerse.Application/
COPY src/FanVerse.Infrastructure/FanVerse.Infrastructure.csproj src/FanVerse.Infrastructure/
COPY src/FanVerse.Api/FanVerse.Api.csproj src/FanVerse.Api/

RUN dotnet restore src/FanVerse.Api/FanVerse.Api.csproj

COPY src/ src/

RUN dotnet publish src/FanVerse.Api/FanVerse.Api.csproj \
    -c Release \
    -o /app/publish \
    --no-restore

# Stage 2: Run the application
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime

WORKDIR /app

ENV ASPNETCORE_HTTP_PORTS=8080

COPY --from=build /app/publish .

USER $APP_UID

EXPOSE 8080

ENTRYPOINT ["dotnet", "FanVerse.Api.dll"]
