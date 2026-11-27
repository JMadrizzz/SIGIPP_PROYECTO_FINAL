FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src

COPY SIGIPP.csproj .
RUN dotnet restore SIGIPP.csproj

COPY . .
RUN dotnet publish SIGIPP.csproj -c Release -o /app/publish --no-restore /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:8.0
WORKDIR /app
COPY --from=build /app/publish .

EXPOSE 80
ENTRYPOINT ["sh", "-c", "dotnet SIGIPP.dll --urls http://0.0.0.0:${PORT:-80}"]
