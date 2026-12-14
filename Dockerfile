FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY HamNavaMusic.sln ./
COPY HamNavaMusic/HamNavaMusic.csproj HamNavaMusic/
COPY HamNavaMusic.Application/HamNavaMusic.Application.csproj HamNavaMusic.Application/
COPY HamNavaMusic.Domain/HamNavaMusic.Domain.csproj HamNavaMusic.Domain/
COPY HamNavaMusic.Infrastructure/HamNavaMusic.Infrastructure.csproj HamNavaMusic.Infrastructure/
COPY HamNavaMusic.Tests/HamNavaMusic.Tests.csproj HamNavaMusic.Tests/

RUN dotnet restore HamNavaMusic/HamNavaMusic.csproj

COPY . .
RUN dotnet publish HamNavaMusic/HamNavaMusic.csproj \
    -c Release \
    -o /app/publish \
    /p:UseAppHost=false \
    /p:DebugType=portable \
    /p:DebugSymbols=true

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app

RUN apt-get update && apt-get install -y --no-install-recommends \
    curl \
    fonts-dejavu-core \
    fontconfig \
    libfreetype6 \
    && rm -rf /var/lib/apt/lists/*

RUN mkdir -p /app/keys /app/App_Data /app/wwwroot/uploads \
    && chown -R 1654:1654 /app/keys /app/App_Data /app/wwwroot/uploads

COPY --from=build /app/publish .

ENV ASPNETCORE_URLS=http://+:8080 \
    ASPNETCORE_ENVIRONMENT=Production

EXPOSE 8080

USER 1654

HEALTHCHECK --interval=15s --timeout=5s --start-period=30s --retries=3 \
    CMD curl -fsS http://127.0.0.1:8080/health || exit 1

ENTRYPOINT ["dotnet", "HamNavaMusic.dll"]
