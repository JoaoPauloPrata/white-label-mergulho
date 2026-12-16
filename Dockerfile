# AzuliaWhiteLabel API (Fly.io, see fly.toml).
#   docker build -t azulia-whitelabel-api .
#   docker run -p 8080:8080 --env-file .env azulia-whitelabel-api
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY Directory.Build.props ./
COPY src/ src/
RUN dotnet publish src/AzuliaWhiteLabel.Api -c Release -o /app

FROM mcr.microsoft.com/dotnet/aspnet:10.0
# Npgsql probes GSSAPI on connect and logs an error when libgssapi_krb5 is missing.
RUN apt-get update && apt-get install -y --no-install-recommends libgssapi-krb5-2 && rm -rf /var/lib/apt/lists/*
WORKDIR /app
COPY --from=build /app .
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
USER $APP_UID
ENTRYPOINT ["dotnet", "AzuliaWhiteLabel.Api.dll"]
