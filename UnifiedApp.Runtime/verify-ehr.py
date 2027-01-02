"""Run on fresh synthetic hosts, separately from smoke.py. Changes in-memory policies."""
import os
from playwright.sync_api import sync_playwright, expect

medical = "http://localhost:5313"
path = "/api/records"
expect.set_options(timeout=20000)
with sync_playwright() as pw:
    def session(role="Administrator", partner="Hospital", patient="P001"):
        client = pw.request.new_context(base_url=medical)
        response = client.post("/demo/session", data=dict(partner=partner,role=role,patient=patient))
        assert response.ok
        token = response.json()["token"]
        client.dispose()
        return pw.request.new_context(base_url=medical,extra_http_headers={"Authorization": "Bearer " + token})

    guest = pw.request.new_context(base_url=medical)
    for endpoint in [path, path + "/context", "/views/records", "/events", "/settings/records"]:
        assert guest.get(endpoint).status == 401
    admin = session()
    clinic = session(partner="Clinic")
    other = session(patient="P002")
    reception = session("Receptionist")
    auditor = session("Auditor")
    denied = session("Billing")
    for endpoint in [path,path+"/1",path+"/context","/views/records"]:
        assert denied.get(endpoint).status == 403
    assert reception.get("/settings/records").status == 403
    assert reception.get(path+"/1").json()["detail"] is None
    assert all(r["detail"] is None for r in reception.get(path).json()["rows"])
    assert admin.get(path+"/context").headers["cache-control"] == "no-store"
    assert clinic.get(path+"/context").json()["fields"][0]["label"] == "Membership ID"
    data = dict(name="Scope check",detail="Private",status="Filed",version=1,fields=dict(text1="ABC"))
    assert auditor.post(path,data=data).status == 403
    assert auditor.delete(path+"/1?version=1&revision=1").status == 403
    assert admin.post(path,data={**data,"fields":{"date1":"2026-01-01"}}).status == 400
    assert admin.post(path,data={**data,"fields":{"ddl1":"Invalid"}}).status == 400
    created = admin.post(path,data=data)
    assert created.status == 201, created.text()
    row = path+"/"+str(created.json()["id"])
    assert clinic.get(row).status == other.get(row).status == 404
    assert auditor.put(row,data=data).status == 403
    print("Authentication boundary, direct denials, field projection, validation and isolation passed")

    browser = pw.chromium.launch(executable_path=os.getenv("CHROMIUM"))
    controls = browser.new_page()
    peer = browser.new_page()
    errors = []
    for page in [peer,controls]:
        page.on("pageerror",lambda e: errors.append(str(e)))
        page.set_default_timeout(15000)
    peer.goto(medical+"/work/medical")
    expect(peer.locator("tbody")).to_contain_text("Scope check")
    peer.locator("#role").select_option("Nurse")
    peer.locator("#modules").get_by_text("Records",exact=True).click()
    expect(peer.locator("#new")).to_be_visible()
    expect(peer.locator("[data-delete]")).to_have_count(0)
    expect(peer.locator("nav")).not_to_contain_text("Page settings")
    controls.goto("http://localhost:5310/work/settings")
    controls.locator("#target").select_option("records")
    expect(controls.locator(".field").first.locator("input").first).to_have_value("Insurance reference")
    controls.locator(".field").first.locator("input").first.fill("Policy code")
    controls.locator(".field").first.get_by_label("Required").check()
    controls.locator(".role").filter(has_text="Nurse").get_by_label("create").uncheck()
    controls.get_by_label("Rows per page").fill("2")
    controls.get_by_text("Save settings").click()
    expect(peer.locator("thead")).to_contain_text("Policy code")
    expect(peer.locator("#new")).to_have_count(0)
    expect(peer.locator("tbody tr")).to_have_count(2)
    assert admin.post(path,data=data).status == 409
    assert admin.post(path,data={**data,"version":2,"fields":{}}).status == 400
    assert session("Nurse").post(path,data={**data,"version":2}).status == 403
    assert clinic.get(path+"/context").json()["version"] == 1
    peer.locator("#patient").select_option("P002")
    peer.locator("#modules").get_by_text("Records",exact=True).click()
    expect(peer.locator("summary")).to_contain_text("P002")
    peer.locator("#partner").select_option("Clinic")
    peer.locator("#modules").get_by_text("Records",exact=True).click()
    expect(peer.locator("thead")).to_contain_text("Membership ID")
    expect(peer.locator("#new")).to_be_visible()
    peer.locator("#new").click()
    peer.locator("[name=name]").fill("Test")
    peer.locator("[name=detail]").fill("Document")
    peer.locator("[name=text1]").fill("MEM-42")
    peer.locator("[name=date1]").fill("2027-01-30")
    peer.locator("dialog [type=submit]").click()
    expect(peer.locator("tbody")).to_contain_text("MEM-42")
    expect(peer.locator("tbody")).to_contain_text("2027-01-30")
    peer.locator("#new").click()
    peer.locator("[name=name]").fill("Draft")
    settings = clinic.get("/settings/records").json()
    settings["partnerConfigs"]["pageSize"] = 4
    assert clinic.put("/settings/records",data=settings).ok
    expect(peer.locator("dialog #notice")).to_contain_text("configuration changed")
    expect(peer.locator("dialog [type=submit]")).to_be_disabled()
    assert clinic.put("/settings/records",data=settings).status == 409
    handoff = browser.new_page()
    scripts = []
    handoff.on("request", lambda r: scripts.append(r.url))
    handoff.goto("http://localhost:5314/work/clinical/handoff")
    expect(handoff.locator("h2").first).to_have_text("Handoff checklist",timeout=15000)
    assert not any("/dist/grid-" in url or "/dist/page-" in url for url in scripts)
    settings = admin.get("/settings/tests").json()
    settings["partnerConfigs"]["enabled"] = False
    assert admin.put("/settings/tests",data=settings).ok
    assert admin.get("/api/tests").status == admin.get("/views/tests").status == 403
    assert not errors, errors
    browser.close()
    print("Admin editor, live SSE changes, version conflicts, dictionary CRUD and patient switch passed")
