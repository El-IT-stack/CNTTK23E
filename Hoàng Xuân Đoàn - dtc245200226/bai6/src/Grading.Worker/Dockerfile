FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY ["src/EduSubmit.Contracts/EduSubmit.Contracts.csproj", "src/EduSubmit.Contracts/"]
COPY ["src/Grading.Worker/Grading.Worker.csproj", "src/Grading.Worker/"]
RUN dotnet restore "src/Grading.Worker/Grading.Worker.csproj"

COPY src/EduSubmit.Contracts/ src/EduSubmit.Contracts/
COPY src/Grading.Worker/ src/Grading.Worker/
WORKDIR /src/src/Grading.Worker
RUN dotnet publish "Grading.Worker.csproj" --configuration Release --output /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/runtime:10.0 AS final
WORKDIR /app
COPY --from=build /app/publish .
ENTRYPOINT ["dotnet", "Grading.Worker.dll"]
