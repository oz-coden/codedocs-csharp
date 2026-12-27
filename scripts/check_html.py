"""Exercise a packaged file:// snapshot, without a server or external requests."""
import json
import shutil
from urllib.parse import urlencode
from playwright.sync_api import sync_playwright, expect


def check(root, cases):
    entries = json.loads((root / "search-index.json").read_text(encoding="utf-8"))
    def url(name):
        item = next(x for x in entries if x["name"] == name and x["kind"] == "Class")
        return root.as_uri() + "/" + item["url"]

    with sync_playwright() as p:
        browser = p.chromium.launch(executable_path=shutil.which("google-chrome"))
        page = browser.new_page(viewport={"width": 1366, "height": 900})
        errors = []
        page.on("pageerror", lambda error: errors.append(str(error)))
        page.on("request", lambda req: errors.append(req.url) if req.url.startswith("http") else None)
        page.add_init_script("""Object.defineProperty(navigator, "clipboard", {
            value: {writeText: async text => { window.lastCopy = text; }}
        })""")
        page.goto(url("Gateway"))
        copies = []
        for button in page.locator("article").filter(has_text="Take(").locator(".copy-md").all():
            button.click()
            copies.append(page.evaluate("window.lastCopy"))
        assert len(copies) == 2 and all(text.count("Accepts tokens from either side.") == 1 for text in copies), copies
        assert {next(line for line in text.splitlines() if "Take(" in line) for text in copies} == {
            "public void Take(East.Token token)", "public void Take(West.Token token)"}
        page.locator("h1 .copy-md").click()
        copied = page.evaluate("window.lastCopy")
        assert copied.count("Accepts tokens from either side.") == 1 and "East.Token" in copied and "West.Token" in copied
        page.goto(url("Book"))
        expect(page.locator("html")).to_have_attribute("data-density", "compact")
        assert not page.evaluate("!!window.CODEDOCS_SEARCH")
        page.click("[data-d=comfortable]")
        page.reload()
        expect(page.locator("html")).to_have_attribute("data-density", "comfortable")
        expect(page.locator("#contents")).to_contain_text("Echo<T>(string, T)")
        page.locator("#filter").fill("Find")
        expect(page.locator(".members tbody tr:visible")).to_have_count(2)
        expect(page.locator("article:visible")).to_have_count(2)
        page.locator("h1 .copy-md").click()
        copied = page.evaluate("window.lastCopy")
        assert copied.startswith("```csharp") and copied.count("Find(") == 2 and "Title" not in copied, copied
        context = '// Range [left, right) & "bounds".'
        assert copied.count(context) == 1 and copied.index(context) < copied.index("class Book"), copied
        page.locator("article:visible .copy-md").first.click()
        single = page.evaluate("window.lastCopy")
        assert single.count("Find(") == 1 and single.count(context) == 1 and "Title" not in single, single
        origin = page.locator(".facets select[aria-label=Origin]")
        page.locator("#criteria summary").click()
        origin.select_option("True")
        expect(page.locator("article:visible")).to_have_count(0)
        origin.select_option("")
        page.locator("#criteria summary").click()
        page.locator("#contents").get_by_text("Title", exact=True).click()
        expect(page.locator("article:visible")).to_have_count(3)
        page.locator("#filter").fill("")
        page.locator(".members").get_by_role("link", name="Other", exact=True).first.hover()
        expect(page.locator(".peek")).to_be_visible()
        page.keyboard.press("Escape")
        expect(page.locator(".peek")).to_be_hidden()
        page.locator(".switch").get_by_text("Explorer").click()
        expect(page.locator("#explorer")).to_contain_text("Other")
        page.locator("aside input").fill("Catalog")
        expect(page.locator("#explorer").get_by_text("Book",exact=True)).to_be_visible()
        page.locator("aside input").fill("")
        page.locator(".switch").get_by_text("Explorer").click()
        page.keyboard.press("/")
        page.fill("#search", "Find")
        expect(page.locator("#suggestions strong")).to_have_count(2)
        page.keyboard.press("ArrowDown")
        expect(page.locator("#suggestions [aria-selected=true]")).to_have_count(1)
        page.keyboard.press("Enter")
        expect(page.locator("article:target")).to_contain_text("Find")
        page.set_viewport_size({"width": 375, "height": 812})
        expect(page.locator("aside")).to_be_hidden()
        assert page.evaluate("document.documentElement.scrollWidth <= innerWidth")
        page.goto((root / "search.html").as_uri())
        page.locator('#scope [aria-label="param"]').select_option("string")
        expect(page.locator("#matches")).to_contain_text("Echo")
        expect(page.locator("#result-count")).to_contain_text("2 results")
        page.locator('#scope [aria-label="documented"]').select_option("true")
        expect(page.locator("#result-count")).to_contain_text("0 results")
        for q, names in cases:
            page.goto((root / "search.html").as_uri() + "?" + urlencode({"q": q}))
            expect(page.locator("#result-count")).to_contain_text(f"{len(names)} results")
            labels = page.locator("#matches strong").all_text_contents()
            assert len(labels) == len(names) and all(n in label for n,label in zip(names,labels)), (q,labels)
        page.fill("#search", "name:/[/")
        expect(page.locator("#result-count")).to_contain_text("Invalid regex")
        assert not errors, errors
        touch = browser.new_page(has_touch=True, is_mobile=True, viewport={"width": 390, "height": 844})
        touch.goto((root / "alphabetical.html").as_uri())
        expect(touch.locator('main a[href^="#"] + .peek-btn')).to_have_count(0)
        touch.goto((root / "search.html").as_uri() + "?q=name:Find")
        expect(touch.locator("#matches .peek-btn")).to_have_count(2)
        touch.locator("#matches .peek-btn").first.tap()
        expect(touch.locator(".peek")).to_contain_text("Find")
        touch.locator(".peek button").tap()
        touch.fill("#search", "name:Echo")
        expect(touch.locator("#matches .peek-btn")).to_have_count(1)
        touch.locator("#matches .peek-btn").tap()
        expect(touch.locator(".peek")).to_contain_text("Echo")
        assert touch.evaluate("document.documentElement.scrollWidth <= innerWidth")
        touch.close()
        plain = browser.new_page(java_script_enabled=False)
        plain.goto(url("Book"))
        assert plain.locator("article:visible").count() >= 7
        assert plain.locator("header a:visible").count() > 1
        browser.close()
        print("PASS: offline search, previews, navigation, filters, density, layout and no-script fallback.")
