"""Sources upstream split apart, read as one text for the guard tests."""

from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]

HANDLER_PARTS = (
    "v2rayN/ServiceLib/Handler/Data/ConfigDbHandler.cs",
    "v2rayN/ServiceLib/Handler/Data/ConfigTextHandler.cs",
    "v2rayN/ServiceLib/Handler/Data/ConfigDbQuery.cs",
)


def handler_text(root: Path | None = None) -> str:
    """ConfigHandler.cs, after upstream split it into the three Handler/Data files."""
    base = root or ROOT
    return "\n".join((base / part).read_text(encoding="utf-8-sig") for part in HANDLER_PARTS)
