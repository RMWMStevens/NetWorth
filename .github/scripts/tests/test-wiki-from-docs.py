#!/usr/bin/env python3
"""Tests of wiki-from-docs.py. They run the script into local folders: no network.

Run from the repo folder: python .github/scripts/tests/test-wiki-from-docs.py
"""

import importlib.util
import re
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path

SCRIPT = Path(__file__).resolve().parent.parent / "wiki-from-docs.py"
SPEC = importlib.util.spec_from_file_location("wiki_from_docs", SCRIPT)
wiki = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(wiki)

SLUG = "octocat/example"
LINK_IN_OUTPUT = re.compile(r"!?\[[^\]]*\]\(([^)\s]+)")


def make_repo(root, files):
    for rel, content in files.items():
        target = root / rel
        target.parent.mkdir(parents=True, exist_ok=True)
        target.write_bytes(content.encode("utf-8"))


def make_wiki(root):
    root.mkdir(parents=True, exist_ok=True)
    subprocess.run(["git", "init", "--quiet", str(root)], check=True)


def commit_all(root):
    """Commit every file, so git rm can remove them: a fresh clone has no untracked files."""
    subprocess.run(["git", "-C", str(root), "add", "-A"], check=True)
    subprocess.run(
        ["git", "-C", str(root), "-c", "user.name=Test", "-c", "user.email=test@example.test",
         "commit", "--quiet", "-m", "seed"],
        check=True,
    )


def commit_count(root):
    result = subprocess.run(
        ["git", "-C", str(root), "rev-list", "--count", "HEAD"],
        check=True, capture_output=True, text=True,
    )
    return int(result.stdout.strip())


class PageNamesTests(unittest.TestCase):
    def test_names_come_from_the_path(self):
        with tempfile.TemporaryDirectory() as tmp:
            repo = Path(tmp)
            make_repo(repo, {
                "README.md": "# Example\n",
                "docs/README.md": "# Docs\n",
                "docs/features/recipes.md": "# Recipes\n",
                "docs/decisions/20261206-hosting.md": "# Hosting\n",
            })
            pages = wiki.generate(repo, SLUG)
            self.assertEqual(
                sorted(pages),
                ["Home.md", "README.md", "_Sidebar.md", "decisions-20261206-hosting.md", "features-recipes.md"],
            )

    def test_two_files_for_one_page_fail_and_name_both(self):
        with tempfile.TemporaryDirectory() as tmp:
            repo = Path(tmp)
            make_repo(repo, {
                "README.md": "# Example\n",
                "docs/a-b.md": "# One\n",
                "docs/a/b.md": "# Two\n",
            })
            with self.assertRaises(SystemExit) as raised:
                wiki.generate(repo, SLUG)
            self.assertIn("docs/a-b.md", str(raised.exception))
            self.assertIn("docs/a/b.md", str(raised.exception))

    def test_names_that_differ_only_by_case_fail(self):
        with tempfile.TemporaryDirectory() as tmp:
            repo = Path(tmp)
            make_repo(repo, {
                "README.md": "# Example\n",
                "docs/News.md": "# One\n",
                "docs/news.md": "# Two\n",
            })
            if len(list((repo / "docs").iterdir())) == 1:
                self.skipTest("this filesystem folds file names that differ only by case")
            with self.assertRaises(SystemExit):
                wiki.generate(repo, SLUG)

    def test_no_sources_fail(self):
        with tempfile.TemporaryDirectory() as tmp:
            with self.assertRaises(SystemExit):
                wiki.generate(Path(tmp), SLUG)

    def test_a_file_that_maps_to_the_sidebar_fails(self):
        with tempfile.TemporaryDirectory() as tmp:
            repo = Path(tmp)
            make_repo(repo, {
                "README.md": "# Example\n",
                "docs/_Sidebar.md": "# Hand sidebar\n",
            })
            with self.assertRaises(SystemExit) as raised:
                wiki.generate(repo, SLUG)
            self.assertIn("_Sidebar", str(raised.exception))


class LinkTests(unittest.TestCase):
    def setUp(self):
        self.tmp = tempfile.TemporaryDirectory()
        self.repo = Path(self.tmp.name)
        make_repo(self.repo, {
            "README.md": (
                "# Example\n\n"
                "See [the docs](docs/README.md) and [recipes](docs/features/recipes.md#amounts).\n"
                "A [licence](LICENSE), an [absent page](docs/absent.md), [an anchor](#top)\n"
                "and [a site](https://example.test/x).\n\n"
                "![a picture](docs/features/pic.png)\n"
            ),
            "LICENSE": "All rights reserved.\n",
            "docs/README.md": "# Docs\n\nBack to [home](../README.md).\n",
            "docs/features/recipes.md": "# Recipes\n\nAn [amount](#amounts) and [home](../../README.md).\n",
        })
        self.pages = wiki.generate(self.repo, SLUG)

    def tearDown(self):
        self.tmp.cleanup()

    def test_every_internal_link_has_a_target(self):
        for name, content in self.pages.items():
            for url in LINK_IN_OUTPUT.findall(content):
                if re.match(r"^[a-zA-Z][a-zA-Z0-9+.-]*:", url) or url.startswith("#"):
                    continue
                page = url.partition("#")[0]
                self.assertIn(f"{page}.md", self.pages, f"{name}: link to {url} has no target")

    def test_a_mirrored_doc_points_at_its_wiki_page(self):
        self.assertIn("[the docs](README)", self.pages["Home.md"])
        self.assertIn("[recipes](features-recipes#amounts)", self.pages["Home.md"])
        self.assertIn("[home](Home)", self.pages["README.md"])
        self.assertIn("[home](Home)", self.pages["features-recipes.md"])

    def test_any_other_relative_link_points_at_the_file_on_github(self):
        self.assertIn(f"[licence](https://github.com/{SLUG}/blob/main/LICENSE)", self.pages["Home.md"])
        self.assertIn(f"[absent page](https://github.com/{SLUG}/blob/main/docs/absent.md)", self.pages["Home.md"])

    def test_an_image_points_at_the_raw_file(self):
        self.assertIn(
            f"![a picture](https://raw.githubusercontent.com/{SLUG}/main/docs/features/pic.png)",
            self.pages["Home.md"],
        )

    def test_absolute_and_anchor_only_links_stay(self):
        self.assertIn("[a site](https://example.test/x)", self.pages["Home.md"])
        self.assertIn("[an anchor](#top)", self.pages["Home.md"])
        self.assertIn("[amount](#amounts)", self.pages["features-recipes.md"])

    def test_a_link_outside_the_repository_stays(self):
        with tempfile.TemporaryDirectory() as tmp:
            repo = Path(tmp)
            make_repo(repo, {
                "README.md": "# Example\n",
                "docs/README.md": "# Docs\n\nSee [outside](../../outside.md).\n",
            })
            pages = wiki.generate(repo, SLUG)
            self.assertIn("[outside](../../outside.md)", pages["README.md"])

    def test_fenced_code_is_not_rewritten(self):
        with tempfile.TemporaryDirectory() as tmp:
            repo = Path(tmp)
            make_repo(repo, {
                "README.md": "# Example\n\n```\n[keep](docs/README.md)\n```\n",
                "docs/README.md": "# Docs\n",
            })
            pages = wiki.generate(repo, SLUG)
            self.assertIn("[keep](docs/README.md)", pages["Home.md"])

    def test_an_image_inside_a_link(self):
        with tempfile.TemporaryDirectory() as tmp:
            repo = Path(tmp)
            make_repo(repo, {
                "README.md": "# Example\n\n[![badge](docs/pic.png)](docs/x.md)\n",
                "docs/x.md": "# X\n",
            })
            pages = wiki.generate(repo, SLUG)
            self.assertIn(
                f"[![badge](https://raw.githubusercontent.com/{SLUG}/main/docs/pic.png)](x)",
                pages["Home.md"],
            )

    def test_an_encoded_path_finds_its_page(self):
        with tempfile.TemporaryDirectory() as tmp:
            repo = Path(tmp)
            make_repo(repo, {
                "README.md": "# Example\n\nSee [the page](docs/my%20page.md).\n",
                "docs/my page.md": "# My page\n",
            })
            pages = wiki.generate(repo, SLUG)
            self.assertIn("[the page](my%20page)", pages["Home.md"])

    def test_a_shorter_fence_inside_a_longer_one_does_not_close_it(self):
        with tempfile.TemporaryDirectory() as tmp:
            repo = Path(tmp)
            make_repo(repo, {
                "README.md": "# Example\n\n````\n```\n[keep](docs/README.md)\n```\n````\n",
                "docs/README.md": "# Docs\n",
            })
            pages = wiki.generate(repo, SLUG)
            self.assertIn("[keep](docs/README.md)", pages["Home.md"])

    def test_a_tagged_fence_line_inside_a_fence_does_not_close_it(self):
        with tempfile.TemporaryDirectory() as tmp:
            repo = Path(tmp)
            make_repo(repo, {
                "README.md": (
                    "# Example\n\n"
                    "```markdown\n"
                    "```python\n"
                    "x = 1\n"
                    "```\n"
                    "[real link](docs/other.md)\n"
                ),
                "docs/other.md": "# Other\n",
            })
            pages = wiki.generate(repo, SLUG)
            # The tagged line is content; the bare fence closes, so the link is real.
            self.assertIn("[real link](other)", pages["Home.md"])


class PageContentTests(unittest.TestCase):
    def test_home_says_where_the_pages_come_from(self):
        with tempfile.TemporaryDirectory() as tmp:
            repo = Path(tmp)
            make_repo(repo, {"README.md": "# Example\n", "docs/README.md": "# Docs\n"})
            pages = wiki.generate(repo, SLUG)
            self.assertTrue(pages["Home.md"].startswith("> This wiki is generated from `README.md` and `docs/`"))
            self.assertIn("on each push to `main` that changes them", pages["Home.md"])
            self.assertIn("change the pages there", pages["Home.md"].lower())

    def test_the_sidebar_groups_pages_by_folder(self):
        with tempfile.TemporaryDirectory() as tmp:
            repo = Path(tmp)
            make_repo(repo, {
                "README.md": "# Example\n",
                "docs/README.md": "# Docs\n",
                "docs/features/recipes.md": "# Recipes\n",
                "docs/features/search.md": "# Search\n",
                "docs/decisions/20261206-hosting.md": "# Hosting\n",
            })
            sidebar = wiki.generate(repo, SLUG)["_Sidebar.md"]
            self.assertIn("* [Home](Home)", sidebar)
            self.assertIn("* [Docs](README)", sidebar)
            self.assertIn("* decisions\n  * [Hosting](decisions-20261206-hosting)", sidebar)
            self.assertIn("* features\n  * [Recipes](features-recipes)\n  * [Search](features-search)", sidebar)


class SyncTests(unittest.TestCase):
    def test_a_page_with_no_source_is_deleted_and_a_hand_edit_is_overwritten(self):
        with tempfile.TemporaryDirectory() as tmp:
            repo = Path(tmp) / "repo"
            make_repo(repo, {"README.md": "# Example\n", "docs/README.md": "# Docs\n"})
            wiki_dir = Path(tmp) / "wiki"
            make_wiki(wiki_dir)
            (wiki_dir / "OldPage.md").write_bytes(b"# Old\n")
            (wiki_dir / "Home.md").write_bytes(b"hand edit\n")
            (wiki_dir / "sub").mkdir()
            (wiki_dir / "sub" / "OldSub.md").write_bytes(b"# Old sub\n")
            commit_all(wiki_dir)

            self.assertTrue(wiki.sync(repo, wiki_dir, SLUG))
            self.assertFalse((wiki_dir / "OldPage.md").exists())
            self.assertFalse((wiki_dir / "sub" / "OldSub.md").exists())
            home = (wiki_dir / "Home.md").read_text(encoding="utf-8")
            self.assertNotIn("hand edit", home)
            self.assertIn("# Example", home)
            self.assertTrue((wiki_dir / "_Sidebar.md").is_file())

    def test_a_run_with_nothing_changed_commits_nothing(self):
        with tempfile.TemporaryDirectory() as tmp:
            repo = Path(tmp) / "repo"
            make_repo(repo, {"README.md": "# Example\n", "docs/README.md": "# Docs\n"})
            wiki_dir = Path(tmp) / "wiki"
            make_wiki(wiki_dir)

            self.assertTrue(wiki.sync(repo, wiki_dir, SLUG))
            self.assertEqual(1, commit_count(wiki_dir))
            self.assertFalse(wiki.sync(repo, wiki_dir, SLUG))
            self.assertEqual(1, commit_count(wiki_dir))

    def test_a_failed_run_leaves_the_wiki_untouched(self):
        with tempfile.TemporaryDirectory() as tmp:
            repo = Path(tmp) / "repo"
            make_repo(repo, {
                "README.md": "# Example\n",
                "docs/a-b.md": "# One\n",
                "docs/a/b.md": "# Two\n",
            })
            wiki_dir = Path(tmp) / "wiki"
            make_wiki(wiki_dir)
            (wiki_dir / "OldPage.md").write_bytes(b"# Old\n")

            with self.assertRaises(SystemExit):
                wiki.sync(repo, wiki_dir, SLUG)
            self.assertTrue((wiki_dir / "OldPage.md").is_file())
            self.assertFalse((wiki_dir / "Home.md").exists())


if __name__ == "__main__":
    unittest.main(verbosity=2)
