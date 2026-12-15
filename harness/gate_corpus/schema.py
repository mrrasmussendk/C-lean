"""Check the subset of JSON Schema used by the native graph and units documents."""

import re
from pathlib import Path
from typing import Any

from gate_corpus.effects import files

TYPES = {"object": dict, "array": list, "boolean": bool, "string": str, "integer": int}


def native_document(path: Path, language: str) -> dict[str, Any]:
    schema = files.load_json(files.repository() / "spec" / "schemas" / f"{path.stem}.schema.json")
    document = files.load_json(path)
    _check(document, schema, "$")
    if document["language"] != language:
        raise ValueError(f"expected language {language}, got {document['language']!r}")
    if not document["spec"]:
        raise ValueError("spec version is empty")
    return document


def _check(value: Any, schema: dict[str, Any], location: str) -> None:
    if "type" in schema and type(value) is not TYPES[schema["type"]]:
        raise ValueError(f"{location}: expected {schema['type']}")
    if "enum" in schema and value not in schema["enum"]:
        raise ValueError(f"{location}: expected one of {schema['enum']}")
    if "minimum" in schema and value < schema["minimum"]:
        raise ValueError(f"{location}: must be at least {schema['minimum']}")
    if "pattern" in schema and not re.fullmatch(schema["pattern"], value):
        raise ValueError(f"{location}: must match {schema['pattern']}")
    if "properties" in schema:
        _fields(value, schema, location)
    if "items" in schema:
        for index, item in enumerate(value):
            _check(item, schema["items"], f"{location}[{index}]")


def _fields(value: dict[str, Any], schema: dict[str, Any], location: str) -> None:
    missing = set(schema["required"]) - value.keys()
    extra = value.keys() - schema["properties"].keys()
    if missing:
        raise ValueError(f"{location}: missing {', '.join(sorted(missing))}")
    if extra and schema["additionalProperties"] is False:
        raise ValueError(f"{location}: unexpected {', '.join(sorted(extra))}")
    for key, field in schema["properties"].items():
        if key in value:
            _check(value[key], field, f"{location}.{key}")
