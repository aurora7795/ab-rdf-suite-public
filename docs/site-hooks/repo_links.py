"""MkDocs hook: links from docs/ to files outside docs/ point at the repository on GitHub.

The markdown files are written to work when browsed on GitHub (``../CONTRIBUTING.md``). The site only contains
``docs/``, so those links are rewritten to GitHub URLs when the site is built.
"""
import re

REPO = "https://github.com/aurora7795/ab-rdf-suite-public"


def on_page_markdown(markdown, page, config, files):
    depth = page.file.src_uri.count("/")  # adr/x.md reaches the repo root with ../../
    prefix = "../" * (depth + 1)
    pattern = re.compile(r"\]\(" + re.escape(prefix) + r"([^)#\s]+)(#[^)\s]*)?\)")

    def repl(m):
        path = m.group(1)
        kind = "tree" if path.endswith("/") or "." not in path.rsplit("/", 1)[-1] else "blob"
        return f"]({REPO}/{kind}/main/{path}{m.group(2) or ''})"

    return pattern.sub(repl, markdown)
