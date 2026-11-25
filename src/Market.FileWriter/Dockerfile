FROM mcr.microsoft.com/dotnet/runtime:10.0-alpine AS base
USER $APP_UID
WORKDIR /app

FROM mcr.microsoft.com/dotnet/sdk:10.0-alpine AS build
ARG BUILD_CONFIGURATION=Release

COPY ["Directory.Build.props", "."]
COPY ["src/Market.FileWriter/Market.FileWriter.csproj", "Market.FileWriter/"]

RUN dotnet restore "Market.FileWriter/Market.FileWriter.csproj"
COPY . .

RUN dotnet build "src/Market.FileWriter/Market.FileWriter.csproj" -c $BUILD_CONFIGURATION -o /app/build

FROM build AS publish
ARG BUILD_CONFIGURATION=Release
RUN dotnet publish "src/Market.FileWriter/Market.FileWriter.csproj" -c $BUILD_CONFIGURATION -o /app/publish /p:UseAppHost=false

FROM base AS final
WORKDIR /app
COPY --from=publish /app/publish .
ENTRYPOINT ["dotnet", "Market.FileWriter.dll"]
