FROM mcr.microsoft.com/dotnet/runtime:8.0 AS base
USER $APP_UID
WORKDIR /app

FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
ARG BUILD_CONFIGURATION=Release
WORKDIR /src
COPY ["MevSnatchBot/MevSnatchBot.csproj", "MevSnatchBot/"]
RUN dotnet restore "MevSnatchBot/MevSnatchBot.csproj"
COPY . .
WORKDIR "/src/MevSnatchBot"
RUN dotnet build "MevSnatchBot.csproj" -c $BUILD_CONFIGURATION -o /app/build

FROM build AS publish
ARG BUILD_CONFIGURATION=Release
RUN dotnet publish "MevSnatchBot.csproj" -c $BUILD_CONFIGURATION -o /app/publish /p:UseAppHost=false

FROM base AS final
WORKDIR /app
COPY --from=publish /app/publish .
ENTRYPOINT ["dotnet", "MevSnatchBot.dll"]
