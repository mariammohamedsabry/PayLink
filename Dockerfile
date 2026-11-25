FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY global.json PayLink.slnx ./
COPY src/PayLink.Api/PayLink.Api.csproj src/PayLink.Api/
COPY tests/PayLink.Tests/PayLink.Tests.csproj tests/PayLink.Tests/
RUN dotnet restore PayLink.slnx

COPY . .
RUN dotnet publish src/PayLink.Api/PayLink.Api.csproj -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
COPY --from=build /app/publish .

ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080
USER $APP_UID
ENTRYPOINT ["dotnet", "PayLink.Api.dll"]
