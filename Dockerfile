# A small production image of the shop: build with the SDK, run on the ASP.NET Core runtime.
FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /source
COPY src/AutoParts.Web/ src/AutoParts.Web/
RUN dotnet publish src/AutoParts.Web --configuration Release --output /app

FROM mcr.microsoft.com/dotnet/aspnet:8.0
WORKDIR /app
COPY --from=build /app .
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
ENTRYPOINT ["dotnet", "AutoParts.Web.dll"]
