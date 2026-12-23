# syntax=docker/dockerfile:1
# Imagen de la API. Varias etapas: la primera tiene el SDK (casi 1 GB) y compila; la final solo
# recibe el resultado. El código fuente y las herramientas no llegan a la imagen que se publica.
FROM mcr.microsoft.com/dotnet/sdk:10.0-noble AS compilar
WORKDIR /codigo
# Primero solo el .csproj: mientras no cambie, Docker reutiliza las dependencias ya descargadas.
COPY src/SistemaCitas.Api/SistemaCitas.Api.csproj src/SistemaCitas.Api/
RUN dotnet restore src/SistemaCitas.Api -r linux-x64 -p:PublishReadyToRun=true
COPY src/ src/
# ReadyToRun compila también a código de máquina. La imagen pesa más, pero el primer ingreso no espera a que
# .NET compile sobre la marcha. Importa en la nube, donde la aplicación se apaga cuando nadie la usa.
RUN dotnet publish src/SistemaCitas.Api -c Release -o /publicado --no-restore -r linux-x64 --self-contained false \
      -p:PublishReadyToRun=true -p:UseAppHost=false -p:DebugType=none

# "chiseled": Ubuntu sin consola ni gestor de paquetes. Menos tamaño y menos cosas que atacar.
# "extra" agrega los idiomas y las zonas horarias que necesitan SQL Server y America/Guayaquil.
FROM mcr.microsoft.com/dotnet/aspnet:10.0-noble-chiseled-extra
WORKDIR /app
COPY --from=compilar /publicado .
# El commit. No es un secreto: /salud/viva lo muestra para saber qué versión está en marcha.
ARG VERSION=local
ENV APP_VERSION=$VERSION \
    ASPNETCORE_HTTP_PORTS=8081 \
    Logging__Console__FormatterName=json \
    Logging__Console__FormatterOptions__IncludeScopes=true
LABEL org.opencontainers.image.source="https://github.com/dbolanos-s/sistema-citas-clinica" \
      org.opencontainers.image.revision=$VERSION
USER $APP_UID
EXPOSE 8081
ENTRYPOINT ["dotnet", "SistemaCitas.Api.dll"]
