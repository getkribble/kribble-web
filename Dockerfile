FROM node:26-alpine AS web
RUN npm install -g pnpm@11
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
COPY --from=web /src/kribble/generators /generators
RUN mkdir /data && for generator in /generators/*/; do mkdir $generator/work; done \
  && chown $APP_UID /generators/*/work && chown -R $APP_UID /data
ENV ASPNETCORE_URLS=http://+:8080 Data=/data Engine=/engine/bin/engine.mjs DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=false
ENV Generators__0__Name=VitePress Generators__0__Folder=/generators/vitepress
USER $APP_UID
VOLUME /data
EXPOSE 8080
WORKDIR /app
ENTRYPOINT ["dotnet", "Server.dll"]
