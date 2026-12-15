FROM mcr.microsoft.com/dotnet/sdk:10.0 AS backend-builder

WORKDIR /src

COPY backend.sln ./
COPY backend.api/backend.api.csproj backend.api/
COPY backend.bll/backend.bll.csproj backend.bll/
COPY backend.dal/backend.dal.csproj backend.dal/
COPY backend.models/backend.models.csproj backend.models/
COPY backend.tests/backend.tests.csproj backend.tests/

RUN dotnet restore backend.api/backend.api.csproj

COPY . .

RUN dotnet publish backend.api/backend.api.csproj \
    -c Release --no-restore -o /app/publish

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS backend

WORKDIR /app

ENV ASPNETCORE_URLS=http://+:5050

EXPOSE 5050

COPY --from=backend-builder /app/publish .

RUN useradd -m backuser && \
    chown -R backuser:backuser /app && \
    chmod -R 755 /app

USER backuser

ENTRYPOINT ["dotnet", "backend.api.dll"]

# alfred — migrations run in Program.cs at startup
