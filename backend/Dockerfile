# The Memories API as a container image. Built by .github/workflows/deploy-backend.yml:
#   docker build -t memories-api backend
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY src/Memories.Api/Memories.Api.csproj src/Memories.Api/
RUN dotnet restore src/Memories.Api/Memories.Api.csproj
COPY src/ src/
RUN dotnet publish src/Memories.Api/Memories.Api.csproj -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app .
# Listens on 8080 as a non-root user (the .NET image's default "app" user).
USER app
EXPOSE 8080
ENTRYPOINT ["dotnet", "Memories.Api.dll"]
