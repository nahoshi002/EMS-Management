"""Prepare the checkout for the GitHub Pages (Jekyll) build.

Run only by .github/workflows/jekyll-gh-pages.yml before Jekyll; the changes stay in the CI checkout and are never committed.

1. Each docs/diagrams/mermaid/*.mmd gets a page (*.md) that draws the diagram, and links to *.mmd point to that page.
2. "{{" and "{%" in Markdown stay plain text. Jekyll reads them as Liquid, so `{{Contact_Name}}` would disappear from the guides.
"""

import re
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
DIAGRAMS = ROOT / "docs" / "diagrams" / "mermaid"
MMD_LINK = re.compile(r"\]\(([^()\s]+?)\.mmd(#[^()\s]*)?\)")
LIQUID = re.compile(r"\{\{|\{%")


def markdown_files():
    for path in ROOT.rglob("*.md"):
        parts = path.relative_to(ROOT).parts[:-1]
        if not any(part.startswith((".", "_")) or part == "node_modules" for part in parts):
            yield path


def update(path, change):
    text = path.read_text(encoding="utf-8")
    new_text = change(text)
    if new_text != text:
        path.write_text(new_text, encoding="utf-8")
        return True
    return False


def main():
    linked = sum(update(p, lambda t: MMD_LINK.sub(r"](\1.md\2)", t)) for p in markdown_files())

    pages = 0
    for source in sorted(DIAGRAMS.glob("*.mmd")):
        page = source.with_suffix(".md")
        if page.exists():
            continue
        diagram = source.read_text(encoding="utf-8").strip()
        first_line = diagram.splitlines()[0] if diagram else ""
        title = first_line.lstrip("%").strip() if first_line.startswith("%%") else source.stem
        code, _, name = title.partition(" ")
        heading = f"{code} – {name}" if name else code
        page.write_text(
            f"# {heading}\n\n"
            f"[← Danh mục sơ đồ](../README.md) · [Mã nguồn Mermaid]({source.name})\n\n"
            f"```mermaid\n{diagram}\n```\n",
            encoding="utf-8",
        )
        pages += 1

    escaped = sum(update(p, lambda t: LIQUID.sub(lambda m: '{{ "' + m.group(0) + '" }}', t)) for p in markdown_files())

    print(f"Diagram pages: {pages}; files with .mmd links updated: {linked}; files with {{{{ or {{% kept as text: {escaped}")


if __name__ == "__main__":
    main()
