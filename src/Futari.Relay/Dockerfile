FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY src/Futari.Relay/Futari.Relay.csproj src/Futari.Relay/
COPY Directory.Build.props global.json ./
RUN dotnet restore src/Futari.Relay/Futari.Relay.csproj
COPY src/Futari.Relay/ src/Futari.Relay/
RUN dotnet publish src/Futari.Relay/Futari.Relay.csproj -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app .
ENV ASPNETCORE_URLS=http://+:8080 \
    Relay__StoragePath=/data/blobs
RUN mkdir -p /data/blobs && chown -R app:app /data
VOLUME /data
EXPOSE 8080
USER app
ENTRYPOINT ["dotnet", "Futari.Relay.dll"]
