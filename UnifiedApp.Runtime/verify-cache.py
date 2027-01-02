"""Requires fresh running hosts, Playwright and Chromium. Changes in-memory Medical settings."""
import os
from playwright.sync_api import sync_playwright, expect

base = "http://localhost:5310"
medical = "http://localhost:5313"
expect.set_options(timeout=20000)

with sync_playwright() as pw:
    browser = pw.chromium.launch(executable_path=os.getenv("CHROMIUM"))
    context = browser.new_context()
    page = context.new_page()
    requests = []
    page.on("request",lambda r: requests.append(r.url))
    page.goto(base)
    page.wait_for_function("!!navigator.serviceWorker.controller")
    page.locator("#modules").get_by_text("Records",exact=True).click()
    grid = page.locator("[data-grid]")
    expect(grid).to_have_attribute("data-display-source","context")
    page.locator("nav").get_by_text("Overview",exact=True).click()
    page.locator("#modules").get_by_text("Records",exact=True).click()
    expect(grid).to_have_attribute("data-display-source","document")
    assert requests.count(medical + "/api/records/display") == 0
    assert requests.count(medical + "/api/records/context") == 2

    other = context.new_page()
    traffic = []
    other.on("request",lambda r: traffic.append(r.url))
    other.goto(base+"/work/medical")
    expect(other.locator("[data-grid]")).to_have_attribute("data-display-source","context")
    assert not any(url.endswith("/display") for url in traffic)
    expect(other.locator("tbody tr").first).to_be_visible()
    urls = other.evaluate("""async () => (await (await caches.open('harbor-public-v1')).keys()).map(r=>r.url)""")
    assert any("/theme-" in url for url in urls) and any("/grid-" in url for url in urls), urls
    assert all("/dist/" in url and url.endswith((".js",".css")) for url in urls), urls
    # Disable the browser HTTP cache to distinguish worker storage from HTTP reuse.
    cdp = context.new_cdp_session(other)
    cdp.send("Network.enable")
    cdp.send("Network.setCacheDisabled",{"cacheDisabled":True})
    hits = []
    cdp.on("Network.responseReceived",lambda e: hits.append(e["response"]))
    other.reload()
    expect(other.locator("tbody tr").first).to_be_visible()
    assert any(r.get("fromServiceWorker") and "/grid-" in r["url"] for r in hits)
    print("Document hit, fresh context across tabs and fingerprinted asset responses passed")

    api = context.request
    token = api.post(medical+"/demo/session",data=dict(role="Administrator",partner="Hospital",patient="P001")).json()["token"]
    headers = {"Authorization":"Bearer "+token}
    url = medical + "/settings/records"
    config = api.get(url,headers=headers).json()
    config["partnerConfigs"]["compact"] = True
    assert api.put(url,headers=headers,data=config).ok
    expect(page.locator("[data-grid].compact")).to_be_visible()
    expect(other.locator("[data-grid].compact")).to_be_visible()
    assert not any(u.endswith("/display") for u in requests+traffic)
    context.close()
    plain = browser.new_page(service_workers="block")
    plain.goto(medical+"/work/medical")
    expect(plain.locator("[data-grid].compact")).to_be_visible()
    expect(plain.locator("[data-grid]")).to_have_attribute("data-display-source","context")
    print("SSE invalidation, fresh display settings and worker-disabled fallback passed")
    browser.close()
