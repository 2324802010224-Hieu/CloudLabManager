FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /source
COPY backend/ ./
RUN dotnet publish CloudLabManager.API/CloudLabManager.API.csproj -c Release -o /app

FROM mcr.microsoft.com/dotnet/aspnet:10.0.16
USER root
RUN apt-get update && apt-get install -y --no-install-recommends python3 && rm -rf /var/lib/apt/lists/*
WORKDIR /app
COPY --from=build /app/ ./
COPY gitops/render.py ./gitops/render.py
COPY gitops/schemas/ ./gitops/schemas/
ENV ASPNETCORE_HTTP_PORTS=8080 \
    Lab__Python=python3 \
    Lab__RenderPath=/app/gitops/render.py
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["dotnet", "CloudLabManager.API.dll"]
