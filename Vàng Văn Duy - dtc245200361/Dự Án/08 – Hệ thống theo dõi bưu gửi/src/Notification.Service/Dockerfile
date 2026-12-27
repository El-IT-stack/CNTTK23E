FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY src/Notification.Service/Notification.Service.csproj src/Notification.Service/
RUN dotnet restore src/Notification.Service/Notification.Service.csproj
COPY src/Notification.Service/ src/Notification.Service/
RUN dotnet publish src/Notification.Service/Notification.Service.csproj -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app/publish .
ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080
ENTRYPOINT ["dotnet", "Notification.Service.dll"]
