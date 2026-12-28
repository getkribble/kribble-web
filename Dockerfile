FROM node:26-alpine AS web
RUN npm install -g pnpm@11
COPY --from=diagrams . /src/kribble-diagrams
COPY --from=engine . /src/kribble-engine
COPY --from=blocks . /src/kribble-blocks
WORKDIR /src/kribble
COPY product.json build.mjs ./
COPY cli cli
COPY web web
RUN node build.mjs engine
RUN cd web && pnpm install --frozen-lockfile && pnpm build
COPY generators generators
RUN for generator in generators/*/; do (cd $generator && pnpm install --frozen-lockfile) || exit 1; done

FROM mcr.microsoft.com/dotnet/sdk:10.0-alpine AS server
WORKDIR /src
COPY product.json ./
COPY server server
RUN dotnet publish server/Server -c Release -o /app

FROM mcr.microsoft.com/dotnet/aspnet:10.0-alpine
RUN apk add --no-cache git fontconfig icu-libs krb5-libs libatomic libstdc++
COPY --from=web /usr/local/bin/node /usr/local/bin/
COPY --from=server /app /app
COPY LICENSE /app/
COPY --from=web /src/kribble/web/dist /app/wwwroot
COPY --from=web /src/kribble/dist/engine /engine
# Generators find the styles of pages through links to the packages, so the packages keep their paths.
COPY --from=web /src/kribble/generators /src/kribble/generators
COPY --from=web /src/kribble-engine/typescript/package.json /src/kribble-engine/typescript/
COPY --from=web /src/kribble-engine/typescript/dist/page-ui /src/kribble-engine/typescript/dist/page-ui
COPY --from=web /src/kribble-engine/typescript/src/page-ui /src/kribble-engine/typescript/src/page-ui
COPY --from=web /src/kribble-blocks/typescript/package.json /src/kribble-blocks/typescript/
COPY --from=web /src/kribble-blocks/typescript/dist /src/kribble-blocks/typescript/dist
COPY --from=web /src/kribble-blocks/typescript/src /src/kribble-blocks/typescript/src
RUN mkdir /data && for generator in /src/kribble/generators/*/; do mkdir $generator/work; done \
  && chown $APP_UID /src/kribble/generators/*/work && chown -R $APP_UID /data
ENV ASPNETCORE_URLS=http://+:8080 Data=/data Engine=/engine/bin/engine.mjs DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=false
ENV Generators__0__Name=VitePress Generators__0__Folder=/src/kribble/generators/vitepress
USER $APP_UID
VOLUME /data
EXPOSE 8080
WORKDIR /app
ENTRYPOINT ["dotnet", "Server.dll"]
