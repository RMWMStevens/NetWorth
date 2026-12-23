#!/usr/bin/env python3
"""Mirror README.md and docs/ into the GitHub wiki of the repository.

Page names: the root README.md becomes Home; a file under docs/ takes its path
under docs/, without the extension, with / replaced by - (docs/features/recipes.md
becomes features-recipes). Two files that map to one page name fail the run.

Links: a relative link to a mirrored doc points at its wiki page; any other
relative link points at the file on GitHub (blob/main), an image at the raw file.
Absolute links and anchor-only links stay as they are. Fenced code blocks are
never rewritten.

sync brings a clone of the wiki repository in line with the docs: it removes
every tracked file, writes the generated pages, and commits only when something
changed. The workflow clones, runs sync and pushes; this script never touches
the network.
"""

import argparse
import os
import posixpath
import re
import subprocess
from pathlib import Path, PurePosixPath
from urllib.parse import quote, unquote

HOME_NOTICE = (
    "> This wiki is generated from `README.md` and `docs/` in the repository, on each push to `main` that changes them. "
    "Change the pages there; an edit made here is overwritten on the next run."
)

SIDEBAR_NAME = "_Sidebar"
COMMIT_NAME = "github-actions[bot]"
COMMIT_EMAIL = "41898282+github-actions[bot]@users.noreply.github.com"

IMAGE_RE = re.compile(r"!\[([^\]]*)\]\(\s*(<[^>]*>|[^)\s]+)(\s+[^)]*)?\)")
LINK_RE = re.compile(r"\[((?:[^\[\]]|\[[^\]]*\])*)\]\(\s*(<[^>]*>|[^)\s]+)(\s+[^)]*)?\)")
HEADING_RE = re.compile(r"^#\s+(.+?)\s*#*\s*$")
FENCE_RE = re.compile(r"^\s*(`{3,}|~{3,})(.*)$")
SCHEME_RE = re.compile(r"^[a-zA-Z][a-zA-Z0-9+.-]*:")


def fail(message):
    raise SystemExit(f"wiki-from-docs: error: {message}")


def page_name(rel):
    """The wiki page name of a file under docs/, from its path under docs/."""
    under = rel.relative_to("docs")
    return str(under.with_suffix("")).replace("/", "-")


def collect_sources(repo):
    """All mirrored files as (repo-relative path, page name), or fail."""
    sources = []
    if (repo / "README.md").is_file():
        sources.append((PurePosixPath("README.md"), "Home"))
    docs = repo / "docs"
    if docs.is_dir():
        for file in sorted(docs.rglob("*.md")):
            rel = PurePosixPath(file.relative_to(repo).as_posix())
            sources.append((rel, page_name(rel)))
    if not sources:
        fail("no sources found: expected README.md or Markdown files under docs/; nothing was written or deleted")
    seen = {}
    for rel, name in sources:
        key = name.lower()
        if key == SIDEBAR_NAME.lower():
            fail(f"{rel} maps to the page name {SIDEBAR_NAME}, which the generated sidebar uses; rename the file")
        if key in seen:
            fail(f"two files map to the wiki page '{name}': {seen[key]} and {rel}; rename one of them")
        seen[key] = rel
    return sources


def rewrite_url(url, source_rel, name_by_path, slug, is_image):
    if SCHEME_RE.match(url) or url.startswith("//") or url.startswith("#"):
        return url
    wrapped = url.startswith("<") and url.endswith(">")
    inner = url[1:-1] if wrapped else url
    path_part, _, anchor = inner.partition("#")
    if not path_part:
        return url
    path_part = unquote(path_part)
    base = str(PurePosixPath(source_rel).parent)
    if base == ".":
        target = posixpath.normpath(path_part)
    else:
        target = posixpath.normpath(posixpath.join(base, path_part))
    if target == ".." or target.startswith("../"):
        return url  # points outside the repository; broken in the source already
    suffix = f"#{anchor}" if anchor else ""
    if not is_image and target in name_by_path:
        return quote(name_by_path[target]) + suffix
    if is_image:
        return f"https://raw.githubusercontent.com/{slug}/main/{quote(target)}"
    return f"https://github.com/{slug}/blob/main/{quote(target)}{suffix}"


def rewrite_links(text, source_rel, name_by_path, slug):
    out = []
    fence = None
    for line in text.splitlines(keepends=True):
        match = FENCE_RE.match(line)
        if fence is not None:
            # Close only on the same character, at least as long as the opening fence,
            # with nothing but spaces or tabs after it: a fence line with an info
            # string inside an open fence is content, not a closer (CommonMark 0.31.2,
            # section 4.5).
            if (
                match
                and match.group(1)[0] == fence[0]
                and len(match.group(1)) >= len(fence)
                and not match.group(2).strip(" \t\r\n")
            ):
                fence = None
            out.append(line)
            continue
        if match:
            fence = match.group(1)
            out.append(line)
            continue

        def replace_image(m):
            label, url, title = m.groups()
            new = rewrite_url(url, source_rel, name_by_path, slug, is_image=True)
            return f"![{label}]({new}{title or ''})"

        def replace_link(m):
            label, url, title = m.groups()
            new = rewrite_url(url, source_rel, name_by_path, slug, is_image=False)
            return f"[{label}]({new}{title or ''})"

        # Images first: an image inside a link label is rewritten before the outer link.
        line = IMAGE_RE.sub(replace_image, line)
        out.append(LINK_RE.sub(replace_link, line))
    return "".join(out)


def first_heading(repo, rel, fallback):
    for line in (repo / rel).read_text(encoding="utf-8").splitlines():
        match = HEADING_RE.match(line)
        if match:
            return match.group(1).replace("[", "\\[").replace("]", "\\]")
    return fallback


def render_sidebar(repo, sources):
    lines = ["* [Home](Home)"]
    loose = []
    groups = {}
    for rel, name in sources:
        if rel == PurePosixPath("README.md"):
            continue
        parts = rel.relative_to("docs").parts
        if len(parts) == 1:
            loose.append((rel, name))
        else:
            groups.setdefault(parts[0], []).append((rel, name))
    for rel, name in loose:
        lines.append(f"* [{first_heading(repo, rel, name)}]({quote(name)})")
    for folder in sorted(groups):
        lines.append(f"* {folder}")
        for rel, name in sorted(groups[folder], key=lambda item: item[1]):
            lines.append(f"  * [{first_heading(repo, rel, name)}]({quote(name)})")
    return "\n".join(lines) + "\n"


def generate(repo, slug):
    """Every wiki page as {file name: content}. Fails before anything is written."""
    sources = collect_sources(repo)
    name_by_path = {str(rel): name for rel, name in sources}
    pages = {}
    for rel, name in sources:
        text = (repo / rel).read_text(encoding="utf-8")
        text = rewrite_links(text, rel, name_by_path, slug)
        if rel == PurePosixPath("README.md"):
            text = HOME_NOTICE + "\n\n" + text
        pages[f"{name}.md"] = text
    pages[f"{SIDEBAR_NAME}.md"] = render_sidebar(repo, sources)
    return pages


def git(wiki, *args):
    """Run git in the wiki clone and return its stdout. Stderr is not captured, so a
    failing command's own error reaches the console (and the CI log)."""
    result = subprocess.run(
        ["git", "-C", str(wiki), *args], check=True, stdout=subprocess.PIPE, text=True
    )
    return result.stdout


def sync(repo, wiki, slug):
    """Bring the wiki clone in line with the docs. Returns True when it committed."""
    pages = generate(repo, slug)
    # git rm takes tracked files only, in subfolders too; a fresh clone has no untracked files.
    git(wiki, "rm", "-r", "--quiet", "--ignore-unmatch", ".")
    for filename, content in pages.items():
        (wiki / filename).write_bytes(content.encode("utf-8"))
    git(wiki, "add", "-A")
    if not git(wiki, "status", "--porcelain"):
        print("the wiki already matches the docs; nothing to commit")
        return False
    git(
        wiki,
        "-c", f"user.name={COMMIT_NAME}",
        "-c", f"user.email={COMMIT_EMAIL}",
        "commit", "--quiet", "-m", "Update the wiki from the docs",
    )
    print(f"committed: {len(pages)} pages")
    return True


def main():
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("--repo", required=True, type=Path, help="the repository checkout")
    parser.add_argument("--wiki", required=True, type=Path, help="a clone of the wiki repository")
    args = parser.parse_args()
    slug = os.environ.get("GITHUB_REPOSITORY")
    if not slug:
        fail("no repository name: set GITHUB_REPOSITORY to owner/name")
    sync(args.repo, args.wiki, slug)


if __name__ == "__main__":
    main()
