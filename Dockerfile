FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY web/*.csproj web/packages.lock.json web/
RUN dotnet restore web --locked-mode
COPY app/Mail.cs app/Invoice*.cs app/MailboxWorkbook.cs app/PortalBrowser.cs app/Sync.cs app/InvoiceTemplate.xlsx app/
COPY web/*.cs web/
COPY web/Access/ web/Access/
COPY web/Intake/ web/Intake/
COPY web/Books/ web/Books/
COPY web/Migrations/ web/Migrations/
COPY web/wwwroot/ web/wwwroot/
RUN dotnet publish web -c Release --no-restore -o /out

FROM mcr.microsoft.com/dotnet/aspnet:10.0-noble AS runtime
FROM mcr.microsoft.com/playwright:v1.66.0-noble
COPY --from=runtime /usr/share/dotnet /usr/share/dotnet
ENV DOTNET_ROOT=/usr/share/dotnet PATH="/usr/share/dotnet:${PATH}" ASPNETCORE_URLS=http://+:8080 TZ=Asia/Ho_Chi_Minh \
    MTL_DATA=/data MTL_DB_PASSWORD_FILE=/run/secrets/db_password
WORKDIR /srv
RUN install -d -o pwuser -g pwuser -m 700 /data /keys
COPY --from=build /out/ ./
RUN chmod 755 /srv/.playwright/node/linux-x64/node
USER pwuser
EXPOSE 8080
ENTRYPOINT ["dotnet", "MTLInvoice.Web.dll"]
