FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY global.json PayLink.slnx ./
COPY src/PayLink.Domain/PayLink.Domain.csproj src/PayLink.Domain/
COPY src/PayLink.Application/PayLink.Application.csproj src/PayLink.Application/
COPY src/PayLink.Infrastructure/PayLink.Infrastructure.csproj src/PayLink.Infrastructure/
COPY src/PayLink.Api/PayLink.Api.csproj src/PayLink.Api/
COPY src/PayLink.Worker/PayLink.Worker.csproj src/PayLink.Worker/
COPY src/PayLink.MockBillers/PayLink.MockBillers.csproj src/PayLink.MockBillers/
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
