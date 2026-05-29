FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY MyJaegerPoc.csproj .
RUN dotnet restore MyJaegerPoc.csproj
COPY . .
RUN dotnet publish MyJaegerPoc.csproj -c Release -o /app/publish

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
COPY --from=build /app/publish .
EXPOSE 8080
ENTRYPOINT ["dotnet", "MyJaegerPoc.dll"]