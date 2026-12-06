FROM mcr.microsoft.com/dotnet/sdk:9.0 AS build
WORKDIR /src
COPY src/ src/
RUN dotnet publish src/HotelManagement.Api/HotelManagement.Api.csproj -c Release -o /app

FROM mcr.microsoft.com/dotnet/aspnet:9.0
WORKDIR /app
COPY --from=build /app .
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
RUN mkdir -p /app/.hotel-keys && chown $APP_UID /app/.hotel-keys
USER $APP_UID
ENTRYPOINT ["dotnet", "HotelManagement.Api.dll"]
