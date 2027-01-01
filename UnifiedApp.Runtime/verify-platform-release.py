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
    expect(page.locator("body")).to_have_attribute("data-crud-source", source, timeout=15000)
    expect(page.locator("tbody tr").first).to_be_visible(timeout=15000)
    expect(page.locator("[data-release-probe]")).to_have_count(int(marker))
    page.close()


with TemporaryDirectory() as temp, ExitStack() as hosts:
    candidate = Path(temp) / "Platform"
    shutil.copytree(ROOT / "Platform", candidate, ignore=shutil.ignore_patterns("bin", "obj"))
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
    subprocess.run(["dotnet", "build", "-m:1", "-p:UseSharedCompilation=false",
                    "-p:NuGetAudit=false"], cwd=candidate, check=True)
    check(browser, urls[1], "Local fallback", False)
    with serve(candidate, 5310):
        for url in urls + ["http://localhost:5310/work/billing"]:
            check(browser, url, "Platform", True)
            print("Updated template visible at", url)
    assert all(p.poll() is None for p in processes)
    browser.close()
    print("Pass: same four running business processes across upgrade and outage")
