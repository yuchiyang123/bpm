# 前端：產生靜態檔
FROM node:22-alpine AS web
WORKDIR /src
COPY web/package.json web/package-lock.json ./
# postinstall 會跑 nuxt prepare，需要設定檔，所以先跳過，建置時會自己準備
RUN npm ci --no-audit --no-fund --ignore-scripts
COPY web/ ./
RUN npm run build

# 後端
FROM mcr.microsoft.com/dotnet/sdk:9.0 AS api
WORKDIR /src
COPY api/Bpm.Api.csproj ./
RUN dotnet restore
COPY api/ ./
RUN dotnet publish -c Release --no-restore -o /out

# 同一個 port 提供網頁和 /api，不用 root 執行
FROM mcr.microsoft.com/dotnet/aspnet:9.0
WORKDIR /app
COPY --from=api /out ./
COPY --from=web /src/.output/public ./wwwroot
RUN mkdir /data && chown $APP_UID /data
ENV ASPNETCORE_HTTP_PORTS=8080 Storage__Root=/data
VOLUME /data
EXPOSE 8080
USER $APP_UID
ENTRYPOINT ["dotnet", "Bpm.Api.dll"]
