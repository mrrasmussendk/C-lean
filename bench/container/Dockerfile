# The tools every arm carries in its container: C-Lean built from this checkout, Ruff and the wrapper around Claude Code.
# Built with the repository root as context. Every arm gets the same image; the wrapper decides which layer it uses.
ARG BASE=ghcr.io/astral-sh/uv:python3.12-trixie-slim
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS core
WORKDIR /source
COPY core core
COPY spec spec
RUN dotnet publish core/src/Gate -c Release --self-contained -p:PublishSingleFile=true -o /gate

FROM ${BASE}
ENV UV_PYTHON_INSTALL_DIR=/opt/bench/pythons
# C-Lean's Python adapter needs 3.13. The benchmark's own code runs on the image's 3.12, so this one stays private.
RUN mkdir -p /opt/bench/bin /opt/bench/turns /opt/bench/c-lean/core/bin && uv venv --python 3.13 /opt/bench/python \
 && uv pip install --python /opt/bench/python/bin/python pyyaml==6.0.3 ruff==0.14.10
COPY --from=core /gate /opt/bench/c-lean/core/native
COPY core/bin/gate /opt/bench/c-lean/core/bin/gate
COPY packages/python /opt/bench/c-lean/packages/python
COPY spec /opt/bench/c-lean/spec
COPY bench/container/*.py bench/container/ruff.toml bench/container/architecture.yaml /opt/bench/
RUN mkdir -p /opt/bench/c-lean/packages/python/.venv/bin \
 && printf '#!/bin/sh\nexec /opt/bench/python/bin/python "$@"\n' > /opt/bench/c-lean/packages/python/.venv/bin/python3 \
 && chmod a+x /opt/bench/c-lean/packages/python/.venv/bin/python3 \
 && printf '#!/bin/sh\n/opt/bench/c-lean/core/bin/gate "$@"\ncode=$?\n[ "$1" = hook ] && [ $code = 1 ] && echo failed >> /workspace/.gate/log/failures\nexit $code\n' > /opt/bench/bin/c-lean \
 && printf '#!/bin/sh\nexec /opt/bench/python/bin/python /opt/bench/agent.py "$@"\n' > /opt/bench/bin/bench-agent \
 && printf '#!/bin/sh\n/opt/bench/python/bin/python /opt/bench/linter_hook.py\ncode=$?\n[ $code = 1 ] && echo failed >> /workspace/.claude/failures\nexit $code\n' > /opt/bench/bin/bench-linter \
 && printf '#!/bin/sh\nexec /opt/bench/python/bin/python /opt/bench/turn.py "$@"\n' > /opt/bench/turns/claude \
 && chmod -R a+rX /opt/bench && chmod a+x /opt/bench/bin/* /opt/bench/turns/claude && /opt/bench/bin/c-lean version
