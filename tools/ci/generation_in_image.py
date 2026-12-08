"""Proves the built service image can generate a case (ADR-0033): every file the generator needs is in it and its engine runs.

    docker run --rm -i <image> python - < tools/ci/generation_in_image.py
"""
import os
import sys

from server.generation import live

result = live.build("S2", "advanced", [], [os.environ["ENGINE_CLI"]], mode="assessment", seed=5)
if result.package is None:
    sys.exit(f"the image cannot generate a case: {result.rejected}")
print("generated", result.package["id"])
