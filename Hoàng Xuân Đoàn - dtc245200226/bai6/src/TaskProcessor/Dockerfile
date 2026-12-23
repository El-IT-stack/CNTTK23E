FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY ["src/Messaging.Contracts/Messaging.Contracts.csproj", "src/Messaging.Contracts/"]
COPY ["src/TaskProcessor/TaskProcessor.csproj", "src/TaskProcessor/"]
RUN dotnet restore "src/TaskProcessor/TaskProcessor.csproj"

COPY src/Messaging.Contracts/ src/Messaging.Contracts/
COPY src/TaskProcessor/ src/TaskProcessor/
WORKDIR /src/src/TaskProcessor
RUN dotnet publish "TaskProcessor.csproj" --configuration Release --output /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/runtime:10.0 AS final
WORKDIR /app
COPY --from=build /app/publish .
ENTRYPOINT ["dotnet", "TaskProcessor.dll"]
