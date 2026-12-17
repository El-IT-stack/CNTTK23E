FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY ["src/EduSubmit.Contracts/EduSubmit.Contracts.csproj", "src/EduSubmit.Contracts/"]
COPY ["src/Submission.Api/Submission.Api.csproj", "src/Submission.Api/"]
RUN dotnet restore "src/Submission.Api/Submission.Api.csproj"

COPY src/EduSubmit.Contracts/ src/EduSubmit.Contracts/
COPY src/Submission.Api/ src/Submission.Api/
WORKDIR /src/src/Submission.Api
RUN dotnet publish "Submission.Api.csproj" --configuration Release --output /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app
COPY --from=build /app/publish .
ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080
ENTRYPOINT ["dotnet", "Submission.Api.dll"]
