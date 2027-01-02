"""Build 1,000 temporary MVC actions using a shared Razor view. No live repository edits."""
from pathlib import Path
from tempfile import TemporaryDirectory
from playwright.sync_api import sync_playwright, expect
import os
import shutil
import subprocess
import time

ROOT = Path(__file__).resolve().parent
with TemporaryDirectory() as temp:
    root = Path(temp)
    for folder in ["Services", "CoreApp", "Platform"]:
        shutil.copytree(ROOT/folder,root/folder,ignore=shutil.ignore_patterns("bin","obj"))
    host = root/"CoreApp"
    actions = '\n'.join(f"""
    [WorkspacePage("item","Reference","Description","Open")]
    public IActionResult Sample{i:04}() =>
        PartialView("~/Views/CoreApp/Team.cshtml",HttpContext.Context().Page);""" for i in range(1000))
    (host/"Controllers"/"GeneratedController.cs").write_text(
        'using Microsoft.AspNetCore.Mvc;\n[Route("views")]\npublic class GeneratedController : WorkspaceController {\n'
        + actions + '\n}',encoding="utf-8")
    subprocess.run(["dotnet","build","-p:NuGetAudit=false","-m:1"],cwd=host,check=True)
    origin = "http://localhost:5391"
    process = subprocess.Popen(["dotnet","bin/Debug/net8.0/CoreApp.dll","--urls",origin],
                               cwd=host,stdout=subprocess.DEVNULL)
    try:
        with sync_playwright() as pw:
            browser = pw.chromium.launch(executable_path=os.getenv("CHROMIUM"))
            page = browser.new_page()
            requests = []
            page.on("request",lambda r: requests.append(r.url))
            page.route("http://localhost:5310/**",lambda r:r.abort())
            for _ in range(120):
                try:
                    if page.request.get(origin+"/dist/shell.json").ok:
                        break
                except Exception:
                    time.sleep(.25)
            start = time.perf_counter()
            with page.expect_response("**/demo/session") as session:
                page.goto(origin)
            menu = session.value.json()["pages"]
            assert len(menu) == 1003
            search = page.get_by_placeholder("Find a page")
            expect(page.locator("#modules a")).to_have_count(25)
            print(f"Menu ready in {time.perf_counter()-start:.2f}s for {len(menu)} entries")
            for key in ["Sample0000","Sample0500","Sample0999"]:
                search.fill(key)
                page.locator("#modules a").click()
                expect(page.locator("h1")).to_have_text(key)
                expect(page.locator(".pages span")).to_have_text("No matching items")
            assert sum("/views/" in url for url in requests) == 3
            assert sum("/dist/grid-" in url for url in requests) == 1
            assert not any("/dist/page-" in url for url in requests)
            print("Three selected MVC views, one controls bundle, no page scripts")
            browser.close()
    finally:
        process.terminate()
        process.wait(timeout=15)
