FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /work
COPY src/PocketPay.Api/*.csproj src/PocketPay.Api/
COPY src/PocketPay.Application/*.csproj src/PocketPay.Application/
COPY src/PocketPay.Domain/*.csproj src/PocketPay.Domain/
COPY src/PocketPay.Infrastructure/*.csproj src/PocketPay.Infrastructure/
RUN dotnet restore src/PocketPay.Api/PocketPay.Api.csproj
COPY src/ src/
RUN dotnet publish src/PocketPay.Api -c Release --no-restore -o /app

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app .
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["dotnet", "PocketPay.Api.dll"]
