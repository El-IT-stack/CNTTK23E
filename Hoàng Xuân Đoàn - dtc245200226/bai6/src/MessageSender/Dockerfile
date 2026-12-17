FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY ["src/Messaging.Contracts/Messaging.Contracts.csproj", "src/Messaging.Contracts/"]
COPY ["src/MessageSender/MessageSender.csproj", "src/MessageSender/"]
RUN dotnet restore "src/MessageSender/MessageSender.csproj"

COPY src/Messaging.Contracts/ src/Messaging.Contracts/
COPY src/MessageSender/ src/MessageSender/
WORKDIR /src/src/MessageSender
RUN dotnet publish "MessageSender.csproj" --configuration Release --output /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/runtime:10.0 AS final
WORKDIR /app
COPY --from=build /app/publish .
ENTRYPOINT ["dotnet", "MessageSender.dll"]
