# syntax=docker/dockerfile:1

FROM node:26-alpine AS frontend
WORKDIR /build
COPY package.json yarn.lock ./
# The stand-in of init-package-json (a resolution of package.json) must exist before the install.
COPY tools/stubs ./tools/stubs
# Node 26 no longer bundles Corepack: install it, it then provides the Yarn 1 of packageManager.
RUN npm install -g corepack && corepack enable && yarn install --frozen-lockfile
COPY frontend ./frontend
RUN yarn build

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS backend
ARG VERSION=0.0.0-dev
WORKDIR /build
COPY global.json Directory.Build.props Directory.Packages.props ./
COPY src ./src
RUN dotnet publish src/Portarr.Host/Portarr.Host.csproj -c Release -o /app -p:Version=${VERSION} \
    && mkdir /config

# Chiseled image: no shell, no package manager, non-root user by default. The "-extra" variant adds tzdata and ICU, which the
# next run of a CronJob or a backup plan needs to be read in its own time zone.
FROM mcr.microsoft.com/dotnet/aspnet:10.0-noble-chiseled-extra
WORKDIR /app
COPY --from=backend /app ./
COPY --from=frontend /build/_output/UI ./wwwroot
# The chiseled image has no shell to create folders: copy an empty one owned by the app user.
COPY --from=backend --chown=1654:1654 /config /config
ENV PORTARR__DATAFOLDER=/config
# The app user of the chiseled image, stated so that nothing reads this image as running as root.
USER 1654:1654
VOLUME /config
EXPOSE 8484
ENTRYPOINT ["dotnet", "Portarr.dll"]
