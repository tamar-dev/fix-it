# 1. Build the React site
FROM node:22-alpine AS web
WORKDIR /web
COPY web/package.json web/package-lock.json ./
RUN npm ci
COPY web/ ./
RUN npx tsc -b && npx vite build --outDir /out/wwwroot --emptyOutDir

# 2. Build and publish the .NET server
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS api
WORKDIR /src
COPY src/SederBabayit.Domain/*.csproj src/SederBabayit.Domain/
COPY src/SederBabayit.Application/*.csproj src/SederBabayit.Application/
COPY src/SederBabayit.Infrastructure/*.csproj src/SederBabayit.Infrastructure/
COPY src/SederBabayit.Api/*.csproj src/SederBabayit.Api/
RUN dotnet restore src/SederBabayit.Api/SederBabayit.Api.csproj
COPY src/ src/
RUN dotnet publish src/SederBabayit.Api/SederBabayit.Api.csproj -c Release -o /app --no-restore

# 3. Run
FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=api /app ./
COPY --from=web /out/wwwroot ./wwwroot
ENV ASPNETCORE_ENVIRONMENT=Production \
    DOTNET_CLI_TELEMETRY_OPTOUT=1
USER $APP_UID
EXPOSE 8080
CMD ["dotnet", "SederBabayit.Api.dll"]
