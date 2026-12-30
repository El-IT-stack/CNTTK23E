FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY src/Shared/ Shared/
COPY src/BackendWorker/BackendWorker.csproj BackendWorker/
RUN dotnet restore BackendWorker/BackendWorker.csproj
COPY src/BackendWorker/ BackendWorker/
RUN dotnet publish BackendWorker/BackendWorker.csproj -c Release -o /app --no-restore /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app .
ENV ASPNETCORE_HTTP_PORTS=8080
HEALTHCHECK --interval=10s --timeout=5s --start-period=10s --retries=3 \
  CMD ["dotnet", "BackendWorker.dll", "--health"]
ENTRYPOINT ["dotnet", "BackendWorker.dll"]
