# syntax=docker/dockerfile:1

FROM mcr.microsoft.com/dotnet/sdk:11.0 AS build
WORKDIR /src

COPY version.json ./
COPY src/ ./src/

# 剔除测试工程生成纯运行时解决方案，一次性还原并编译框架、宿主及全部业务插件（自动触发 CopyPlugin 归集到 plugins/）
RUN sed '/<Folder Name="\/Tests\/">/,/<\/Folder>/d' src/ACLPlugins.slnx > src/ACLPlugins.Runtime.slnx \
    && dotnet restore src/ACLPlugins.Runtime.slnx \
    && dotnet build src/ACLPlugins.Runtime.slnx -c Release --no-restore -p:RestoreClientLibraries=false \
    && dotnet publish src/ACLPlugins.Host/ACLPlugins.Host.csproj -c Release --no-restore -o /app/publish -p:RestoreClientLibraries=false -p:SkipBuiltinPlugins=true -p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:11.0 AS final
WORKDIR /app

RUN apt-get update \
    && apt-get install -y --no-install-recommends curl ca-certificates tzdata \
    && rm -rf /var/lib/apt/lists/*

COPY --from=build /app/publish ./
COPY --from=build /src/src/ACLPlugins.Host/plugins ./plugins

RUN mkdir -p /app/App_Data/attachments /app/logs

ENV ASPNETCORE_ENVIRONMENT=Production \
    ASPNETCORE_URLS=http://0.0.0.0:5252 \
    TZ=Asia/Shanghai

EXPOSE 5252

HEALTHCHECK --interval=10s --timeout=5s --start-period=30s --retries=5 \
    CMD curl -fsS http://127.0.0.1:5252/healthz || exit 1

ENTRYPOINT ["dotnet", "ACLPlugins.Host.dll"]
