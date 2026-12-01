#!/usr/bin/env python3
"""List FreePlay chart keys from a local Unity Addressables catalog or game ZIP."""

from __future__ import annotations

import argparse
import json
import re
import sys
import zipfile
from pathlib import Path

if hasattr(sys.stdout, "reconfigure"):
    sys.stdout.reconfigure(encoding="utf-8")


KEY_RE = re.compile(rb"FreePlay_track\.([A-Za-z0-9]+)_([0-2])", re.IGNORECASE)
CATALOG_SUFFIX = "/streamingassets/aa/catalog.bin"


def read_catalog(source: Path) -> bytes:
    if source.is_dir():
        matches = list(source.rglob("catalog.bin"))
        matches = [p for p in matches if p.as_posix().lower().endswith(CATALOG_SUFFIX)]
        if len(matches) != 1:
            raise ValueError(f"expected one Addressables catalog.bin under {source}, found {len(matches)}")
        return matches[0].read_bytes()

    if zipfile.is_zipfile(source):
        with zipfile.ZipFile(source) as archive:
            matches = [n for n in archive.namelist() if n.lower().endswith(CATALOG_SUFFIX)]
            if len(matches) != 1:
                raise ValueError(f"expected one Addressables catalog.bin in {source}, found {len(matches)}")
            return archive.read(matches[0])

    if source.is_file():
        return source.read_bytes()
    raise FileNotFoundError(source)


def read_metadata(path: Path | None) -> dict[str, dict]:
    if path is None:
        return {}
    data = json.loads(path.read_text(encoding="utf-8-sig"))
    tracks = data.get("initialinfo", {}).get("tracks", [])
    result = {}
    for track in tracks:
        key = str(track.get("trackItemKey", ""))
        if key.startswith("track."):
            result[key[len("track."):].lower()] = track
    return result


def scan(data: bytes) -> dict[str, set[int]]:
    result: dict[str, set[int]] = {}
    for match in KEY_RE.finditer(data):
        slug = match.group(1).decode("ascii").lower()
        difficulty = int(match.group(2))
        result.setdefault(slug, set()).add(difficulty)
    return result


def make_report(source: Path, keys: dict[str, set[int]], metadata: dict[str, dict], build: str | None) -> str:
    label = build or source.name
    lines = [
        "# FreePlay 本地曲谱资源盘点",
        "",
        f"- 来源：`{label}`",
        "- 方法：从本地 Unity Addressables `catalog.bin` 中提取 `FreePlay_track.<key>_<difficulty>` 键。",
        "- 说明：catalog 键只能证明目录中登记了资源，不能单独证明曲目可正常游玩；测试键和旧资源需另行验证。",
        "",
        f"- 曲目资源键：{len(keys)} 个",
        f"- 有内嵌曲目元数据：{len(set(keys) & set(metadata))} 个",
        f"- 只有资源键、没有内嵌元数据：{len(set(keys) - set(metadata))} 个",
        f"- 只有内嵌元数据、没有曲谱资源键：{len(set(metadata) - set(keys))} 个",
        "",
        "| Key | 难度资源后缀 | 元数据标题（若有） |",
        "|---|---|---|",
    ]
    for slug in sorted(keys):
        diffs = ", ".join(str(n) for n in sorted(keys[slug]))
        title = metadata.get(slug, {}).get("title", "—")
        suffix = metadata.get(slug, {}).get("titleSuffix", "")
        title = f"{title} {suffix}" if suffix and title != "—" else title
        title = str(title).replace("|", "\\|").replace("\n", " ")
        lines.append(f"| `{slug}` | {diffs} | {title} |")
    lines.extend(["", "资源键中没有元数据的条目应视为待核验项，不自动加入离线歌单。", ""])
    return "\n".join(lines)


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("source", type=Path, help="catalog.bin、包含游戏文件的目录，或原始游戏 ZIP")
    parser.add_argument("--metadata", type=Path, help="离线数据 JSON（读取 initialinfo.tracks 用于对照）")
    parser.add_argument("--build", help="报告中显示的游戏 Build 标签")
    parser.add_argument("--output", type=Path, help="将 Markdown 报告写入指定文件；省略则输出到终端")
    args = parser.parse_args()

    try:
        keys = scan(read_catalog(args.source))
        metadata = read_metadata(args.metadata)
        report = make_report(args.source, keys, metadata, args.build)
    except (OSError, ValueError, zipfile.BadZipFile, json.JSONDecodeError) as exc:
        print(f"error: {exc}", file=sys.stderr)
        return 2

    if args.output:
        args.output.parent.mkdir(parents=True, exist_ok=True)
        args.output.write_text(report, encoding="utf-8", newline="\n")
    else:
        print(report)
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
