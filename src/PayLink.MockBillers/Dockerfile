FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY global.json ./
COPY src/PayLink.MockBillers/PayLink.MockBillers.csproj src/PayLink.MockBillers/
RUN dotnet restore src/PayLink.MockBillers/PayLink.MockBillers.csproj

COPY src/PayLink.MockBillers/ src/PayLink.MockBillers/
RUN dotnet publish src/PayLink.MockBillers/PayLink.MockBillers.csproj -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
COPY --from=build /app/publish .

ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080
USER $APP_UID
ENTRYPOINT ["dotnet", "PayLink.MockBillers.dll"]
