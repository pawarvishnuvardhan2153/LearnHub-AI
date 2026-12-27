# syntax=docker/dockerfile:1
FROM mcr.microsoft.com/dotnet/sdk:10.0.101 AS build
WORKDIR /src
RUN apt-get update \
    && apt-get install -y --no-install-recommends ca-certificates curl \
    && rm -rf /var/lib/apt/lists/*
COPY global.json LearnHubAI.sln ./
COPY src/ ./src/
COPY tests/ ./tests/
RUN dotnet restore LearnHubAI.sln
RUN dotnet publish src/LearnHubAI.Api/LearnHubAI.Api.csproj -c Release --no-restore -o /out/api \
    && dotnet publish src/LearnHubAI.McpServer/LearnHubAI.McpServer.csproj -c Release --no-restore -o /out/mcp
COPY appsettings.example.json /out/api/appsettings.json

# Fetch the exact model revision used by SemanticOptions and verify both files before publish.
FROM build AS model-assets
ARG MODEL_REVISION=1110a243fdf4706b3f48f1d95db1a4f5529b4d41
ARG MODEL_SHA256=6fd5d72fe4589f189f8ebc006442dbb529bb7ce38f8082112682524616046452
ARG TOKENIZER_SHA256=be50c3628f2bf5bb5e3a7f17b1f74611b2561a3a27eeab05e5aa30f411572037
RUN mkdir -p /out/models/all-MiniLM-L6-v2 \
    && curl --fail --location --retry 3 "https://huggingface.co/sentence-transformers/all-MiniLM-L6-v2/resolve/${MODEL_REVISION}/onnx/model.onnx" -o /out/models/all-MiniLM-L6-v2/model.onnx \
    && curl --fail --location --retry 3 "https://huggingface.co/sentence-transformers/all-MiniLM-L6-v2/resolve/${MODEL_REVISION}/tokenizer.json" -o /out/models/all-MiniLM-L6-v2/tokenizer.json \
    && echo "${MODEL_SHA256}  /out/models/all-MiniLM-L6-v2/model.onnx" | sha256sum --check --status \
    && echo "${TOKENIZER_SHA256}  /out/models/all-MiniLM-L6-v2/tokenizer.json" | sha256sum --check --status

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app/src/LearnHubAI.Api
COPY --from=build /out/api/ ./
COPY --from=build /out/mcp/ /app/mcp/
COPY --from=model-assets /out/models/ /app/models/
ENV ASPNETCORE_ENVIRONMENT=Production
EXPOSE 10000
USER $APP_UID
ENTRYPOINT ["dotnet", "LearnHubAI.Api.dll"]
