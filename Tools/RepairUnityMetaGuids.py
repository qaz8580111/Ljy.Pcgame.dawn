#!/usr/bin/env python3
"""修复 Unity 源包 GUID；默认预览，写入时只生成副本。"""

import argparse
from collections import Counter
import json
from pathlib import Path
import re
import shutil
import sys
import uuid


OWNER = re.compile(rb"(?m)^guid:[ \t]*(\S+)")
FIELD = re.compile(rb"(?<![\w-])(guid:[ \t]*)([^\s,}\]]+)")
HEX = re.compile(rb"[0-9a-fA-F]{32}")
BUILTIN = re.compile(rb"0000000000000000[0-9a-fA-F]000000000000000")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("source", type=Path, help="源资产目录，例如 Assets/Dust")
    parser.add_argument("--output", type=Path, help="不存在的新容器目录；省略则只预览")
    parser.add_argument("--mapping", type=Path, help="可信 JSON 对照表：旧 GUID 字符串 → 原始 32 位 GUID")
    parser.add_argument("--format-only", action="store_true", help="允许输出仍有未解析引用的副本，不保证可导入")
    args = parser.parse_args()
    source = args.source.resolve()
    output = args.output.resolve() if args.output else None
    if not source.is_dir():
        parser.error(f"源目录不存在：{source}")
    if output and (output.exists() or output == source or source in output.parents):
        parser.error("输出必须是源目录之外、尚不存在的目录。")

    files = sorted(p for p in source.rglob("*") if p.is_file())
    root_meta = source.with_name(source.name + ".meta")
    if root_meta.is_file():
        files.append(root_meta)

    # 只读取 .meta 和 Unity 文本序列化资源；二进制资产原样复制。
    text = {}
    owners = {}
    for path in files:
        with path.open("rb") as stream:
            if path.suffix.lower() != ".meta" and not stream.read(16).lstrip(b"\xef\xbb\xbf").startswith(b"%YAML"):
                continue
            stream.seek(0)
            data = stream.read()
        text[path] = data
        if path.suffix.lower() == ".meta":
            declarations = OWNER.findall(data.removeprefix(b"\xef\xbb\xbf"))
            if len(declarations) != 1:
                parser.error(f".meta 缺少唯一的顶层 GUID，无法建立映射：{path}")
            owners[path] = declarations[0]
    if not owners:
        parser.error("源目录没有找到 .meta 文件。")

    owner_keys = [v.lower() if HEX.fullmatch(v) else v for v in owners.values()]
    duplicates = [v.decode("ascii", errors="replace") for v, count in Counter(owner_keys).items() if count > 1]
    if duplicates:
        parser.error(f"多个资产使用了同一个源 GUID，无法自动消歧：{', '.join(duplicates[:8])}")
    known = set(owners.values())
    mapping = {}
    if args.mapping:
        supplied = json.loads(args.mapping.read_text(encoding="utf-8-sig"))
        if not isinstance(supplied, dict):
            parser.error("对照表必须是 JSON 对象。")
        for old, new in supplied.items():
            if not isinstance(new, str) or not re.fullmatch(r"[0-9a-fA-F]{32}", new):
                parser.error(f"对照表中的目标 GUID 格式无效：{old}")
            key = old.encode("utf-8")
            if key not in known or HEX.fullmatch(key):
                parser.error(f"对照表中的旧 GUID 不属于本包的异常 .meta：{old}")
            if BUILTIN.fullmatch(new.encode("ascii")):
                parser.error(f"对照表不能使用 Unity 保留 GUID：{new}")
            mapping[key] = new.lower().encode("ascii")

    generated = 0
    for old in owners.values():
        if not HEX.fullmatch(old) and old not in mapping:
            # 确定性生成新 ID；它不是原 GUID，不能用来猜测不匹配的引用。
            mapping[old] = uuid.uuid5(uuid.NAMESPACE_URL, "unity-meta-guid:" + old.hex()).hex.encode("ascii")
            generated += 1
    target_ids = {mapping.get(v, v).lower() for v in owners.values()}
    if len(target_ids) != len(owners):
        parser.error("修复后的 GUID 有碰撞，请检查对照表。")

    changed = {}
    unresolved = {}
    for path, data in text.items():
        # 只替换完整匹配的 guid 字段，不改 fileID、不改其他文本，也不重写编码或换行。
        result = FIELD.sub(lambda m: m[1] + mapping.get(m[2], m[2]), data)
        if result != data:
            changed[path] = result
        for match in FIELD.finditer(result):
            value = match[2].lower()
            if value not in target_ids and not BUILTIN.fullmatch(value):
                unresolved.setdefault(value, path)

    print(f".meta：{len(owners)} 份；需修复：{len(mapping)} 份（新建 ID：{generated}）；改写文件：{len(changed)} 份")
    print(f"包内无法解析的引用：{len(unresolved)} 个不同 GUID（可能含目录外依赖）")
    for value, path in sorted(unresolved.items())[:10]:
        print(f"  {value.decode('ascii', errors='replace')}  @ {path.relative_to(source.parent)}")
    if not output:
        print("预览完成，未写入文件。")
        return 0
    if unresolved and not args.format_only:
        print("未生成副本：请补齐依赖或提供可信的原始 GUID 对照表；只需格式修复时显式指定 --format-only。", file=sys.stderr)
        return 2

    output.mkdir(parents=True, exist_ok=False)
    shutil.copytree(source, output / source.name)
    if root_meta.is_file():
        shutil.copy2(root_meta, output / root_meta.name)
    for path, data in changed.items():
        (output / path.relative_to(source.parent)).write_bytes(data)
    print(f"已输出副本：{output / source.name}")
    if unresolved:
        print("警告：副本仍有包内无法解析的引用，不保证 Unity 导入后引用完整。")
    return 0


if __name__ == "__main__":
    try:
        sys.exit(main())
    except (OSError, ValueError) as error:
        print(f"修复失败：{error}", file=sys.stderr)
        sys.exit(2)
