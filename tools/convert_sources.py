"""Chuyển tài liệu nguồn EMS sang dạng AI đọc tốt: .docx -> .md (pandoc), .xlsx -> .csv (mỗi sheet một tệp).

Cách dùng:
    pip install openpyxl
    python tools/convert_sources.py docs/source

Yêu cầu pandoc trong PATH (https://pandoc.org). Tệp gốc được giữ nguyên.
"""
import csv
import pathlib
import shutil
import subprocess
import sys


def convert_docx(path: pathlib.Path) -> None:
    out = path.with_suffix(".md")
    media = path.parent / (path.stem + "_media")
    subprocess.run(
        ["pandoc", str(path), "-t", "gfm", "--wrap=none", f"--extract-media={media}", "-o", str(out)],
        check=True,
    )
    print(f"docx -> {out}")


def convert_xlsx(path: pathlib.Path) -> None:
    from openpyxl import load_workbook

    wb = load_workbook(path, read_only=True, data_only=True)
    for ws in wb.worksheets:
        safe = "".join(ch if ch.isalnum() or ch in "-_" else "_" for ch in ws.title)
        out = path.parent / f"{path.stem}__{safe}.csv"
        with open(out, "w", newline="", encoding="utf-8-sig") as fh:
            writer = csv.writer(fh)
            for row in ws.iter_rows(values_only=True):
                if row is None or all(v is None for v in row):
                    continue
                writer.writerow(["" if v is None else v for v in row])
        print(f"xlsx -> {out}")


def main() -> None:
    root = pathlib.Path(sys.argv[1] if len(sys.argv) > 1 else "docs/source")
    if shutil.which("pandoc") is None:
        print("Không tìm thấy pandoc; bỏ qua .docx", file=sys.stderr)
    for path in sorted(root.rglob("*")):
        if path.name.startswith("~$"):
            continue
        if path.suffix.lower() == ".docx" and shutil.which("pandoc"):
            convert_docx(path)
        elif path.suffix.lower() == ".xlsx":
            convert_xlsx(path)


if __name__ == "__main__":
    main()
