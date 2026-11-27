FROM mcr.microsoft.com/dotnet/sdk:10.0 AS migrate
WORKDIR /src
COPY . .
RUN dotnet restore ToolMesh.sln && dotnet tool restore
ENTRYPOINT ["dotnet", "ef", "database", "update", "--project", "backend/ToolMesh.Infrastructure/ToolMesh.Infrastructure.csproj", "--startup-project", "backend/ToolMesh.API/ToolMesh.API.csproj"]
