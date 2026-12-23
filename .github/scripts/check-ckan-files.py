#!/usr/bin/env python3
"""Checks that the CKAN packages of a build install every file of its zip, each file from exactly one package.

Usage: check-ckan-files.py <folder with the .ckan files> <unpacked zip>

It reads the install stanzas packages.json uses ("file" or "find", with "filter"), and fails on any other key, so that a stanza it
would get wrong can't pass.
"""
import json
import sys
from pathlib import Path, PurePosixPath


def installed(stanza, files):
    """The files a stanza installs, by CKAN's rules: names compare without case, a filter matches a whole file or folder name."""
    unknown = set(stanza) - {"file", "find", "install_to", "filter"}
    if unknown or ("file" in stanza) == ("find" in stanza):
        sys.exit(f"::error::check-ckan-files.py can't read this install stanza: {json.dumps(stanza)}")

    if "file" in stanza:
        root = PurePosixPath(stanza["file"])
    else:
        # the topmost folder of that name
        name = stanza["find"].lower()
        folders = {p for f in files for p in f.parents if p.name.lower() == name}
        root = min(folders, key=lambda p: len(p.parts), default=None)

    dropped = stanza.get("filter", [])
    dropped = {n.lower() for n in ([dropped] if isinstance(dropped, str) else dropped)}
    return {f for f in files
            if root is not None and (f == root or root in f.parents) and not dropped & {part.lower() for part in f.parts}}


def main():
    ckan_dir, zip_dir = map(Path, sys.argv[1:3])
    files = {PurePosixPath(p.relative_to(zip_dir).as_posix()) for p in zip_dir.rglob("*") if p.is_file()}
    owners = {f: [] for f in files}
    errors = []

    for path in sorted(ckan_dir.glob("*.ckan")):
        package = json.loads(path.read_text(encoding="utf-8"))
        for stanza in package.get("install", []):
            found = installed(stanza, files)
            if not found:
                errors.append(f"{package['identifier']}: nothing in the zip matches {json.dumps(stanza)}")
            for f in found:
                owners[f].append(package["identifier"])
        print(f"{package['identifier']}: {sum(package['identifier'] in o for o in owners.values())} files")

    if not files:
        errors.append(f"no files in {zip_dir}")
    for f, packages in sorted(owners.items()):
        if len(packages) != 1:
            errors.append(f"{f} is installed by {' and '.join(packages) or 'no package'}")

    for e in errors:
        print(f"::error::{e}")
    sys.exit(1 if errors else 0)


if __name__ == "__main__":
    main()
