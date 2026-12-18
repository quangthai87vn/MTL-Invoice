ARG WEB=mtl-invoice-web:p3-check
FROM ${WEB} AS web
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /test
COPY --from=web /srv/MTLInvoice.Web.dll /srv/Microsoft.Playwright.dll /srv/Microsoft.Bcl.AsyncInterfaces.dll ./
COPY Probe.csproj Program.cs ./
RUN dotnet build -c Release --nologo -o /probe
FROM web
COPY --from=build /probe/Probe.dll /srv/
ENTRYPOINT ["dotnet","exec","--runtimeconfig","MTLInvoice.Web.runtimeconfig.json","--depsfile","MTLInvoice.Web.deps.json","Probe.dll"]
