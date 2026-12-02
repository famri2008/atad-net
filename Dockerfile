FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY . .
RUN dotnet restore src/Atad.Web/Atad.Web.csproj
RUN dotnet publish src/Atad.Web/Atad.Web.csproj --configuration Release --no-restore --output /out

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
COPY --from=build /out .

ENV ASPNETCORE_ENVIRONMENT=Production \
	ASPNETCORE_URLS=http://0.0.0.0:10000 \
	ATAD_Urls=http://0.0.0.0:10000 \
	ATAD_Security__RequireHttps=true \
	ATAD_Storage__DataDirectory=/var/data

EXPOSE 10000
ENTRYPOINT ["dotnet", "Atad.Web.dll"]
