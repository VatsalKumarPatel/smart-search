"""Run against five hosts. Inject delay and refused browser connections, then recover."""
import asyncio, os
from playwright.async_api import async_playwright, expect
BASE="http://localhost:5310"
async def main():
    async with async_playwright() as pw:
        browser=await pw.chromium.launch(executable_path=os.getenv("CHROMIUM"))
        page=await browser.new_page(service_workers="block")
        release=asyncio.Event()
        async def slow(route):
            await release.wait()
            try: await route.continue_()
            except Exception: pass
        await page.route("http://localhost:5312/demo/session",slow)
        await page.goto(BASE+"/work/medical",wait_until="commit")
        await expect(page.locator("tbody tr").first).to_be_visible(timeout=20000)
        assert not release.is_set()
        await page.locator("nav").get_by_text("Overview",exact=True).click()
        await expect(page.locator(".cards").get_by_text("Records ›")).to_be_visible()
        release.set()
        # Browser deadline can expire if the host is very slow. Retry without delay.
        await page.unroute("http://localhost:5312/demo/session")
        retry=page.get_by_role("button",name="Reconnect Billing")
        if await retry.is_visible(): await retry.click()
        await expect(page.locator("#modules").get_by_text("Invoices",exact=True)).to_be_visible(timeout=15000)
        await page.close()
        page=await browser.new_page(service_workers="block")
        await page.route("http://localhost:5312/**",lambda route: route.abort())
        await page.goto(BASE+"/work/medical")
        await expect(page.locator("tbody tr").first).to_be_visible()
        await expect(page.get_by_role("button",name="Reconnect Billing")).to_be_visible()
        await page.goto(BASE+"/work/billing")
        await expect(page.locator("h1")).to_have_text("Workspace unavailable")
        await page.unroute("http://localhost:5312/**")
        await page.get_by_role("button",name="Retry",exact=True).click()
        await expect(page.locator("tbody tr").first).to_be_visible(timeout=15000)
        await page.close()
        await browser.close()
        print("Unrelated pending or unavailable host does not block selected page; affected route recovers.")
asyncio.run(main())
