# syntax=docker/dockerfile:1
# Imagen de la interfaz. Node solo compila; en la imagen final queda Nginx con archivos estáticos.
FROM node:24-alpine AS compilar
WORKDIR /codigo
ENV NG_CLI_ANALYTICS=false
COPY package.json package-lock.json ./
RUN npm ci
COPY . .
RUN npm run build

# "unprivileged": Nginx sin root, en el puerto 8080.
FROM nginxinc/nginx-unprivileged:1.29-alpine
ARG VERSION=local
LABEL org.opencontainers.image.source="https://github.com/dbolanos-s/sistema-citas-clinica" \
      org.opencontainers.image.revision=$VERSION
# Dónde está la API. En Docker Compose es otro contenedor; en Azure, el mismo grupo (127.0.0.1).
ENV API_DESTINO=127.0.0.1:8081
# Al arrancar, la imagen sustituye ${API_DESTINO} en las plantillas de esta carpeta.
COPY nginx/default.conf.template /etc/nginx/templates/
COPY --from=compilar /codigo/dist/frontend/browser /usr/share/nginx/html
EXPOSE 8080
