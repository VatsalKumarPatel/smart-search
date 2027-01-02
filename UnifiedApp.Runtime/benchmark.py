"""Run against fresh running hosts. Measures browser milestones, not server throughput."""
import asyncio, json, os, statistics
from playwright.async_api import async_playwright
BASE = "http://localhost:5310"

async def measure():
    async with async_playwright() as pw:
        browser = await pw.chromium.launch(executable_path=os.getenv("CHROMIUM"))
        results = []
        for _ in range(int(os.getenv("RUNS","3"))):
            page = await browser.new_page()
            await page.goto(BASE,wait_until="commit")
            await page.locator("header").wait_for()
            layout = await page.evaluate("performance.now()")
            await page.wait_for_function("document.querySelectorAll('.cards b').length === 4 && [...document.querySelectorAll('.cards b')].every(n=>n.textContent!=='—')",timeout=30000)
            dashboard = await page.evaluate("performance.now()")
            times = []
            for i in range(2):
                if i: await page.locator("nav").get_by_text("Overview",exact=True).click()
                await page.evaluate("window.t=performance.now();document.querySelector('nav a[href*=medical]').click()")
                await page.wait_for_function("!!document.querySelector('tbody tr') && !!document.querySelector('.filters .k-dropdownlist')")
                times.append(await page.evaluate("performance.now()-window.t"))
            await page.goto(BASE,wait_until="commit")
            await page.wait_for_function("document.querySelectorAll('.cards b').length === 4 && [...document.querySelectorAll('.cards b')].every(n=>n.textContent!=='—')")
            results.append(dict(layout=round(layout),dashboard=round(dashboard),firstRecords=round(times[0]),repeatRecords=round(times[1]),reload=round(await page.evaluate("performance.now()"))))
            await page.close()
        print(json.dumps(dict(samples=results,median={k:statistics.median(r[k] for r in results) for k in results[0]})),flush=True)
        for mode in ["slow","unavailable"]:
            page = await browser.new_page(service_workers="block")
            async def fault(route):
                if mode == "slow":
                    await asyncio.sleep(7)
                try: await route.abort()
                except Exception: pass
            await page.route("http://localhost:5312/demo/session",fault)
            await page.goto(BASE+"/work/medical",wait_until="commit")
            await page.wait_for_function("!!document.querySelector('tbody tr')",timeout=30000)
            print(mode,round(await page.evaluate("performance.now()")),flush=True)
            await page.close()
        await browser.close()
asyncio.run(measure())
