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
RUN dotnet publish src/PayLink.Worker/PayLink.Worker.csproj -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/runtime:10.0 AS runtime
WORKDIR /app
COPY --from=build /app/publish .

USER $APP_UID
ENTRYPOINT ["dotnet", "PayLink.Worker.dll"]
