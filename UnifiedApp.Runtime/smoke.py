"""Run against a fresh demo. Requires Python Playwright and Chromium."""
import os
import re
from playwright.sync_api import sync_playwright, expect

modules = {
    "CoreApp": ["Team", "Departments", "Locations"],
    "Billing": ["Invoices", "Payments", "Refunds"],
    "Medical": ["Records", "Prescriptions", "Tests"],
    "Clinical": ["Visits", "Referrals", "Tasks"],
}

def fill_detail(page, value):
    field = page.locator('dialog [name=detail]:visible, dialog .k-numerictextbox input:visible')
    field.click()
    # NumericTextBox swaps its formatted display for the named editor on focus.
    editor = page.locator('dialog input[name=detail]')
    expect(editor).to_be_focused()
    editor.fill(value)
    editor.press("Tab")
    expect(editor).to_have_value(value)


expect.set_options(timeout=20000)
with sync_playwright() as pw:
    browser = pw.chromium.launch(executable_path=os.getenv("CHROMIUM"))
    page = browser.new_page()
    page.set_default_timeout(12000)
    errors = []
    page.on("pageerror", lambda error: errors.append(str(error)))
    base = "http://localhost:5310"
    traffic = []
    page.on("request", lambda request: traffic.append(request.url))
    component = base + "/ui/v1/crud-table"
    page.goto(base)
    expect(page.locator("body")).to_have_attribute("data-shell-source", "Platform", timeout=15000)
    expect(page.locator("body")).to_have_attribute("data-crud-source", "Platform", timeout=15000)
    expect(page.locator("#health")).to_have_text("4 of 4 streams connected")
    page.evaluate("window.initialHeader = document.querySelector('header')")
    assert page.evaluate("window.scrollY") == 0
    for port, (app, titles) in enumerate(modules.items(), 5311):
        origin = f"http://localhost:{port}"
        for index, title in enumerate(titles):
            suffix = "/" + title.lower() if index else ""
            expected = f"{origin}/work/{app.lower()}{suffix}"
            expect(page.locator("#modules").get_by_text(title, exact=True)).to_have_attribute("href", re.compile("^" + re.escape(expected) + "#demo="))
    # Deny further shell traffic before the very first lazy controls import.
    blocked = []
    def deny_shell(route):
        blocked.append(route.request.url)
        route.abort()
    page.route(base + "/**", deny_shell)
    peer = browser.new_page()
    peer.on("pageerror", lambda e: errors.append(str(e)))
    peer.goto("http://localhost:5312" + "/work/billing")
    expect(peer.locator("tbody tr")).to_have_count(5)
    for title in sum(modules.values(), []):
        page.locator("nav").get_by_text(title, exact=True).click()
        page.locator("#new").click()
        page.locator('[name=name]').fill("Smoke <item>")
        fill_detail(page, "25")
        if title == "Payments":
            page.locator("dialog .k-dropdownlist").click()
            page.get_by_role("option", name="Processing", exact=True).click()
        page.get_by_text("Save", exact=True).click()
        expect(page.locator("dialog")).not_to_be_visible()
        page.locator("main [type=search]").fill("Smoke")
        expect(page.locator("tbody")).to_contain_text("Smoke <item>")
        if title == "Payments":
            expect(page.locator("tbody")).to_contain_text("Processing")
        if title == "Invoices":
            expect(peer.locator("tbody")).to_contain_text("Smoke <item>")
            peer.get_by_text("Edit", exact=True).first.click()
        expect(page.locator("tbody tr")).to_have_count(1)
        page.get_by_text("Edit", exact=True).click()
        fill_detail(page, "27")
        page.get_by_text("Save", exact=True).click()
        expect(page.locator("tbody")).to_contain_text("27")
        if title == "Invoices":
            peer.get_by_text("Save", exact=True).click()
            expect(peer.get_by_role("alert")).to_contain_text("changed")
            peer.close()
        page.locator("[data-delete]").click()
        page.locator("dialog [type=submit]").click()
        expect(page.locator("#results")).to_contain_text("No matching items")
        print(title, "CRUD passed")
    page.go_back()
    expect(page.locator("h1")).to_have_text("Referrals")
    page.go_forward()
    expect(page.locator("h1")).to_have_text("Tasks")
    page.get_by_text("Runtime", exact=True).click()
    expect(page.locator("main")).to_contain_text("1 active")
    expect(page.locator("main")).to_contain_text("2 distinct")
    assert page.evaluate("window.initialHeader === document.querySelector('header')")
    page.route("**/dist/manifest.json", lambda route: route.abort())
    page.locator("nav").get_by_text("Invoices").click()
    expect(page.locator("h1")).to_have_text("Workspace unavailable")
    page.unroute("**/dist/manifest.json")
    page.get_by_text("Retry", exact=True).click()
    expect(page.locator("h1")).to_have_text("Invoices")
    page.locator("#next").click()
    expect(page.locator(".pages")).to_contain_text("6–8")
    page.locator(".filters .k-dropdownlist").click()
    page.keyboard.press("Home")
    page.keyboard.press("ArrowDown")
    page.keyboard.press("ArrowDown")
    page.keyboard.press("Enter")
    expect(page.locator("tbody tr")).to_have_count(3)
    page.set_viewport_size({"width": 390, "height": 844})
    page.wait_for_function("document.documentElement.scrollWidth <= innerWidth")
    assert traffic.count(component) == 0
    for port, (host, titles) in enumerate(modules.items(), 5311):
        solo = browser.new_page()
        solo.on("pageerror", lambda e: errors.append(str(e)))
        origin = f"http://localhost:{port}"
        requests = []
        solo.on("request", lambda r: requests.append(r.url))
        solo.goto(origin)
        expect(solo.locator("body")).to_have_attribute("data-crud-source", "Platform")
        expect(solo.locator("body")).to_have_attribute("data-shell-source", "Platform")
        expect(solo.locator("header")).to_contain_text(host)
        solo.locator("#toggle").click()
        expect(solo.locator("#rail")).to_be_hidden()
        solo.locator("#toggle").click()
        expect(solo.locator("#rail")).to_be_visible()
        expect(solo.locator("#health")).to_have_text("1 of 1 streams connected")
        for title in titles:
            key = title.lower()
            session = solo.request.post(origin + "/demo/session",data={"partner":"Hospital","role":"Administrator","patient":"P001"})
            fragment = solo.request.get(f"{origin}/views/{key}", headers={"Authorization":"Bearer "+session.json()["token"]})
            assert fragment.ok and "text/html" in fragment.headers["content-type"]
            html = fragment.text()
            assert f'data-page="{key}"' in html and f">{title}</h1>" in html
            assert "<header" not in html and "<table>" not in html and "<script" not in html
            solo.locator("nav").get_by_text(title, exact=True).click()
            expect(solo.locator("h1")).to_have_text(title)
            expect(solo.locator("tbody tr").first).to_be_visible()
            expect(solo.locator(".filters .k-dropdownlist")).to_be_visible()
        # Cold standalone startup must work without even a cached Platform response.
        remote = [url for url in requests if not url.startswith(origin + "/")]
        assert remote.count(base + "/dist/shell.json") == 1 and remote.count(component) == 0, remote
        assert len([url for url in remote if url.startswith(base + "/dist/shell-")]) == 1, remote
        assert len([url for url in remote if url.startswith(base + "/dist/theme-")]) == 1, remote
        assert len(remote) == 3, remote
        solo.route(base + "/**", lambda route: route.abort())
        solo.reload()
        expect(solo.locator("body")).to_have_attribute("data-shell-source", "Local fallback")
        expect(solo.locator("body")).to_have_attribute("data-crud-source", "Local fallback")
        expect(solo.locator("tbody tr").first).to_be_visible()
        solo.locator("#new").click()
        expect(solo.locator("dialog .k-dropdownlist")).to_be_visible()
        solo.get_by_text("Cancel", exact=True).click()
        expect(solo.locator("h1")).to_have_text(titles[-1])
        solo.close()
        print(host, "standalone passed")
    assert not blocked, blocked
    for port in range(5311, 5315):
        origin = f"http://localhost:{port}"
        assert origin + "/events" in traffic
        for path in ["/views/", "/api/"]:
            assert any(url.startswith(origin + path) for url in traffic), (origin, path)
    assert len([url for url in traffic if "/dist/grid-" in url]) == 1
    assert len([url for url in traffic if "/dist/page-" in url]) == 2
    print("12 direct links, 2 optional page imports, 1 controls import, 0 shell requests after startup")
    page.set_viewport_size({"width": 1280, "height": 800})
    page.locator("#direct").check()
    page.locator("#modules").get_by_text("Refunds", exact=True).click()
    expect(page).to_have_url("http://localhost:5312/work/billing/refunds")
    expect(page.locator("h1")).to_have_text("Refunds")
    assert not errors, errors
    browser.close()
    print("Direct SSE, conflict, history and lifecycle passed")
