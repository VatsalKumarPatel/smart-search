"""Exercise a real Platform-only release. Run after npm run build with all demo ports free."""
from contextlib import ExitStack, contextmanager
from pathlib import Path
from tempfile import TemporaryDirectory
from urllib.request import urlopen
from playwright.sync_api import sync_playwright, expect
import os
import shutil
import subprocess
import time

ROOT = Path(__file__).resolve().parent
APPS = ["CoreApp", "Billing", "Medical", "Clinical"]


@contextmanager
def serve(folder, port):
    origin = f"http://localhost:{port}"
    process = subprocess.Popen(
        ["dotnet", f"bin/Debug/net8.0/{folder.name}.dll", "--urls", origin],
        cwd=folder, stdout=subprocess.DEVNULL)
    try:
        for _ in range(100):
            if process.poll() is not None:
                raise RuntimeError(f"{folder.name} exited during startup")
            try:
                with urlopen(origin + "/dist/shell.json", timeout=1):
                    break
            except OSError:
                time.sleep(0.2)
        else:
            raise TimeoutError(origin)
        yield process
    finally:
        if process.poll() is None:
            process.terminate()
            process.wait(timeout=15)


def check(browser, url, source, marker):
    page = browser.new_page()
    page.goto(url)
    expect(page.locator("body")).to_have_attribute("data-shell-source", source, timeout=20000)
    expect(page.locator("body")).to_have_attribute("data-crud-source", source, timeout=15000)
    expect(page.locator("tbody tr").first).to_be_visible(timeout=15000)
    expect(page.locator("[data-release-probe]")).to_have_count(int(marker))
    for selector in ["#layout", "header", "nav", "#rail", "[data-grid]", "body", ".filters"]:
        expect(page.locator(selector + "[data-updated]")).to_have_count(int(marker))
    assert page.evaluate("getComputedStyle(document.body).getPropertyValue('--probe').trim()") == ("new" if marker else "")
    page.locator("#toggle").click()
    expect(page.locator("#rail")).to_be_hidden()
    page.close()


with TemporaryDirectory(dir=ROOT) as temp, ExitStack() as hosts:
    candidate = Path(temp) / "Platform"
    shutil.copytree(ROOT / "Platform", candidate, ignore=shutil.ignore_patterns("bin", "obj"))
    client = Path(temp) / "Client"
    shutil.copytree(ROOT / "Client", client)
    # Markup, shell behavior, lazy Kendo controls and theme must all update.
    for filename, hook in [
        ("layout.html", '<div id="layout"'), ("header.html", "<header"),
        ("navbar.html", "<nav"), ("right-sidebar.html", "<aside"),
        ("page.html", "<section")
    ]:
        file = client / "layout" / filename
        file.write_text(file.read_text(encoding="utf-8").replace(hook, hook + " data-updated", 1), encoding="utf-8")
    for filename, anchor, statement in [
        ("shell.ts", "export function start() {", 'document.body.dataset.updated = "yes";'),
        ("controls.ts", "filters(change: () => void) {", 'this.root.querySelector(".filters")!.setAttribute("data-updated", "yes");')
    ]:
        file = client / filename
        file.write_text(file.read_text(encoding="utf-8").replace(anchor, anchor + statement), encoding="utf-8")
    with (client / "theme.css").open("a", encoding="utf-8") as css:
        css.write("\nbody{--probe:new}\n")
    partial = candidate / "Views/Shared/_CrudTable.cshtml"
    partial.write_text('<p data-release-probe>Updated by Platform</p>\n' +
                       partial.read_text(encoding="utf-8"), encoding="utf-8")
    processes = [hosts.enter_context(serve(ROOT / app, port))
                 for port, app in enumerate(APPS, 5311)]
    pw = hosts.enter_context(sync_playwright())
    browser = pw.chromium.launch(executable_path=os.getenv("CHROMIUM"))
    urls = [f"http://localhost:{port}/work/{app.lower()}" for port, app in enumerate(APPS, 5311)]
    with serve(ROOT / "Platform", 5310):
        check(browser, urls[1], "Platform", False)
    print("Existing release rendered. Rebuilding only a temporary copy of Platform.")
    subprocess.run(["node", str(ROOT / "build.mjs"), "Platform"], cwd=temp, check=True)
    subprocess.run(["dotnet", "build", "-m:1", "-p:UseSharedCompilation=false",
                    "-p:NuGetAudit=false"], cwd=candidate, check=True)
    for url in urls:
        check(browser, url, "Local fallback", False)
    with serve(candidate, 5310):
        for url in urls + ["http://localhost:5310/work/billing"]:
            check(browser, url, "Platform", True)
            print("Updated template visible at", url)
    assert all(p.poll() is None for p in processes)
    browser.close()
    print("Pass: same four running business processes across upgrade and outage")
