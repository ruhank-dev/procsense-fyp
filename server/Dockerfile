# The ProcSense service image. Build from the repository root:  docker build -f server/Dockerfile -t procsense-server .
# Two stages: the first installs the locked dependencies, the second is a small runtime that runs as an ordinary user.

FROM python:3.12-slim AS builder
COPY --from=ghcr.io/astral-sh/uv:0.13 /uv /bin/uv
ENV UV_COMPILE_BYTECODE=1 UV_LINK_MODE=copy UV_PROJECT_ENVIRONMENT=/opt/venv
WORKDIR /app
COPY server/pyproject.toml server/uv.lock server/.python-version ./server/
RUN uv sync --project server --frozen --no-dev

FROM python:3.12-slim AS runtime
ENV PYTHONUNBUFFERED=1 PYTHONDONTWRITEBYTECODE=1 PATH="/opt/venv/bin:$PATH" PORT=8000
RUN useradd --create-home --uid 10001 app
WORKDIR /app
COPY --from=builder /opt/venv /opt/venv
COPY server ./server
# what the AI gateway reads at run time: the registered prompts and the word lists its validators use (p1-backend-s06)
COPY prompts ./prompts
COPY content/ai ./content/ai
COPY content ./content
COPY tools/composer ./tools/composer
COPY tools/content ./tools/content
COPY tests/golden ./tests/golden
# the case generator builds its proof run with these (ADR-0033)
COPY tools/golden ./tools/golden
COPY docs/research/clinical_verification.md ./docs/research/clinical_verification.md
# the engine and the content it verifies with, prepared by `task server-engine-prepare` (CI does it before the image is built)
COPY server/engine /opt/engine
ENV ENGINE_CLI=/opt/engine/bin/procsense-sim ENGINE_CONTENT_ROOT=/opt/engine/content DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1 DOTNET_BUNDLE_EXTRACT_BASE_DIR=/tmp/dotnet-bundle DOTNET_CLI_TELEMETRY_OPTOUT=1
# The engine runs under a 64 MiB file-size limit (server/verification/runner.py). The .NET runtime's default memory layout (write-xor-execute) makes a very large shared-memory file and is killed by that limit (signal 25, found on Render on 14 Oct 2026); this setting turns the layout off, which is also faster to start.
ENV DOTNET_EnableWriteXorExecute=0
# which commit this image was built from, shown by /health (the publish workflow passes it)
ARG GIT_SHA=unknown
ENV GIT_SHA=${GIT_SHA}
USER app
EXPOSE 8000
# a plain request to /health (it does not touch the database, so a sleeping database never makes the container look dead)
HEALTHCHECK --interval=30s --timeout=5s --start-period=20s CMD ["python", "-c", "import os,urllib.request; urllib.request.urlopen('http://127.0.0.1:%s/health' % os.environ.get('PORT','8000'), timeout=4)"]
CMD ["sh", "-c", "exec uvicorn server.main:app --host 0.0.0.0 --port ${PORT}"]
