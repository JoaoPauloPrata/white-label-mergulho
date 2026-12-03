# API de integração EVO do Azulia.
#   docker build -t azulia-evo .
#   docker run -p 8080:8080 --env-file .env azulia-evo
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY Directory.Build.props AzuliaEvo.slnx ./
COPY src/ src/
RUN dotnet publish src/AzuliaEvo.Api -c Release -o /app

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app .
# ICU para comparar texto localizado da EVO ("Férias") — InvariantGlobalization=false.
ENV PORT=8080
EXPOSE 8080
USER $APP_UID
ENTRYPOINT ["dotnet", "AzuliaEvo.Api.dll"]
