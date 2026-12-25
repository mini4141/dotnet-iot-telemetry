# One file for the three services: docker build --build-arg SERVICE=Api -f services/Dockerfile .
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY global.json nuget.config Directory.*.props ./
COPY services/Shared/*.csproj services/Shared/packages.lock.json services/Shared/
COPY services/Bridge/*.csproj services/Bridge/packages.lock.json services/Bridge/
COPY services/Processor/*.csproj services/Processor/packages.lock.json services/Processor/
COPY services/Api/*.csproj services/Api/packages.lock.json services/Api/
RUN for s in Bridge Processor Api; do dotnet restore services/$s --locked-mode || exit 1; done
COPY services services
ARG SERVICE
RUN dotnet publish services/$SERVICE -c Release --no-restore -o /app

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app .
ARG SERVICE
ENV SERVICE_DLL=$SERVICE.dll
USER $APP_UID
EXPOSE 8080
CMD ["sh", "-c", "exec dotnet $SERVICE_DLL"]
