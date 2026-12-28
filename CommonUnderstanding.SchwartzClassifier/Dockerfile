FROM mcr.microsoft.com/dotnet/sdk:9.0 AS build
WORKDIR /src

COPY CommonUnderstanding.SchwartzClassifier/CommonUnderstanding.SchwartzClassifier.csproj CommonUnderstanding.SchwartzClassifier/
COPY CommonUnderstanding/Services/Social/SchwartzVectorCalculator.cs CommonUnderstanding/Services/Social/
COPY CommonUnderstanding/Services/Social/SchwartzClassifierContracts.cs CommonUnderstanding/Services/Social/
RUN dotnet restore CommonUnderstanding.SchwartzClassifier/CommonUnderstanding.SchwartzClassifier.csproj

COPY CommonUnderstanding.SchwartzClassifier/ CommonUnderstanding.SchwartzClassifier/
RUN dotnet publish CommonUnderstanding.SchwartzClassifier/CommonUnderstanding.SchwartzClassifier.csproj -c Release -o /app/publish --no-restore -p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:9.0 AS runtime
WORKDIR /app
COPY --from=build /app/publish .
ENV ASPNETCORE_URLS=http://0.0.0.0:8080
EXPOSE 8080
USER $APP_UID
ENTRYPOINT ["dotnet", "CommonUnderstanding.SchwartzClassifier.dll"]
