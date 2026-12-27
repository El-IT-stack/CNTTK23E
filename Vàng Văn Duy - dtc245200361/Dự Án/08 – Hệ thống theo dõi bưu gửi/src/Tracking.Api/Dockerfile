FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY src/Tracking.Api/Tracking.Api.csproj src/Tracking.Api/
RUN dotnet restore src/Tracking.Api/Tracking.Api.csproj
COPY src/Tracking.Api/ src/Tracking.Api/
RUN dotnet publish src/Tracking.Api/Tracking.Api.csproj -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app/publish .
RUN mkdir -p /app/data
ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080
ENTRYPOINT ["dotnet", "Tracking.Api.dll"]
