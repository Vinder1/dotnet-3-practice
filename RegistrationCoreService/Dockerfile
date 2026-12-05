FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY RegistrationCoreService.csproj .
RUN dotnet restore RegistrationCoreService.csproj

COPY . .
RUN dotnet publish RegistrationCoreService.csproj -c Release -o /app/publish /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app
COPY --from=build /app/publish .
EXPOSE 8080
ENTRYPOINT ["dotnet", "RegistrationCoreService.dll"]
