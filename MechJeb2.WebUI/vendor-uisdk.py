#!/usr/bin/env python3
"""Copies the ui-sdk modules the web page uses into web/uisdk/, from an unpacked @ui-sdk/web package.

    npm pack @ui-sdk/web@<version>          (in an empty folder; then unpack the .tgz: its files are in package/)
    python -I vendor-uisdk.py <that package folder> <version>

Copies browser/web.css and, from browser/web/, each component module listed in COMPONENTS with every module it imports
(static and dynamic, followed through the chunks), so the DLL carries only what the page can load. Writes web/uisdk/VERSION
and copies the package's LICENSE to uisdk-LICENSE.md (shipped beside MechJeb's own). Run it again after changing COMPONENTS
or the version; it empties web/uisdk/ first.
"""
import os, re, shutil, sys

# the ui-sdk components app.js imports (browser/web/<name>.js)
COMPONENTS = ["button", "checkbox", "switch", "input", "number-input", "toggle", "select", "segmented-control", "alert-dialog"]

IMPORT = re.compile(r"""(?:from\s*|import\s*\(?\s*)["'`](\./[^"'`]+\.js)["'`]""")

pkg, version = sys.argv[1], sys.argv[2]
src = os.path.join(pkg, "browser", "web")
here = os.path.dirname(os.path.abspath(__file__))
out = os.path.join(here, "web", "uisdk")
shutil.rmtree(out, ignore_errors=True)

todo = [c + ".js" for c in COMPONENTS]
seen = set()
while todo:
    rel = os.path.normpath(todo.pop()).replace("\\", "/")
    if rel in seen:
        continue
    seen.add(rel)
    path = os.path.join(src, rel)
    text = open(path, encoding="utf-8").read()
    for m in IMPORT.finditer(text):
        todo.append(os.path.join(os.path.dirname(rel), m.group(1)))
    dest = os.path.join(out, "web", rel)
    os.makedirs(os.path.dirname(dest), exist_ok=True)
    shutil.copyfile(path, dest)

shutil.copyfile(os.path.join(pkg, "browser", "web.css"), os.path.join(out, "web.css"))
with open(os.path.join(out, "VERSION"), "w", encoding="utf-8", newline="\n") as f:
    f.write("@ui-sdk/web " + version + "\n")
shutil.copyfile(os.path.join(pkg, "LICENSE"), os.path.join(here, "uisdk-LICENSE.md"))
size = sum(os.path.getsize(os.path.join(dp, f)) for dp, _, fs in os.walk(out) for f in fs)
print("%d modules and web.css, %.1f KB, in %s" % (len(seen), size / 1024, out))
