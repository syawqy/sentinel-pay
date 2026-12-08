# ---- build ----
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY ["src/SentinelPay.Domain/SentinelPay.Domain.csproj", "src/SentinelPay.Domain/"]
COPY ["src/SentinelPay.Application/SentinelPay.Application.csproj", "src/SentinelPay.Application/"]
COPY ["src/SentinelPay.Infrastructure/SentinelPay.Infrastructure.csproj", "src/SentinelPay.Infrastructure/"]
COPY ["src/SentinelPay.Api/SentinelPay.Api.csproj", "src/SentinelPay.Api/"]
RUN dotnet restore src/SentinelPay.Api/SentinelPay.Api.csproj
COPY . .
RUN dotnet publish src/SentinelPay.Api/SentinelPay.Api.csproj -c Release -o /app/publish

# ---- run ----
FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app/publish .
ENV ASPNETCORE_URLS=http://0.0.0.0:8825 \
    OTEL_SERVICE_NAME=sentinel-pay-api
EXPOSE 8825
ENTRYPOINT ["dotnet", "SentinelPay.Api.dll"]