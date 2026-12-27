"""Serve only the public HTML payload at a project subpath, as on a static host."""
from functools import partial
from http.server import SimpleHTTPRequestHandler, ThreadingHTTPServer
from pathlib import Path
import shutil
import sys
import tempfile
import threading

from playwright.sync_api import expect, sync_playwright


def exercise(base):
    errors = []
    with sync_playwright() as p:
        browser = p.chromium.launch(executable_path=shutil.which("google-chrome"))
        page = browser.new_page(viewport={"width": 1366, "height": 900})
        page.on("pageerror", lambda error: errors.append(str(error)))
        # Regex search builds its worker from a local blob.
        page.on("request", lambda req: errors.append(req.url) if not req.url.startswith((base, "blob:")) else None)
        page.on("response", lambda res: errors.append(res.url) if res.status >= 400 else None)
        page.goto(base)
        expect(page.locator("main h1")).to_contain_text("CodeDocs.CSharp")
        method = page.locator(".notes").get_by_role("link", name="WorkspaceLoader.LoadAsync")
        method_url = method.get_attribute("href")
        page.locator(".notes").get_by_role("link", name="SolutionDocument").click()
        page.locator(".uses").get_by_role("link", name="Uses", exact=True).click()
        expect(page.locator("main h1")).to_contain_text("Uses of CodeDocs.Model.SolutionDocument")
        page.locator(".brand").click()
        page.fill("#search", "kind:method name:/^LoadAsync$/")
        expect(page.locator("#suggestions strong")).to_have_count(1)
        page.keyboard.press("Enter")
        result = page.locator("#matches a")
        expect(result).to_have_count(1)
        expect(result).to_have_attribute("href", method_url)
        result.focus()
        page.keyboard.press("Alt+Enter")
        expect(page.locator(".peek")).to_contain_text("LoadAsync")
        page.locator(".peek").get_by_text("Open definition").click()
        expect(page.locator("article:target")).to_contain_text("LoadAsync")
        page.locator(".switch").get_by_text("Explorer").click()
        expect(page.locator('#explorer [aria-current="page"]')).to_contain_text("WorkspaceLoader")
        page.locator(".brand").click()
        expect(page).to_have_url(base + "index.html")
        units = [page.locator(f"#{key} + table .count-unit").first for key in ("projects", "namespaces")]
        for unit in units:
            expect(unit).to_be_hidden()
        page.set_viewport_size({"width": 390, "height": 844})
        for unit in units:
            expect(unit).to_be_visible()
            expect(unit).to_contain_text("type")
        browser.close()
    assert not errors, errors
    print("PASS: subpath hosting, regex search, preview, deep link, explorer and navigation.")


if __name__ == "__main__":
    with tempfile.TemporaryDirectory() as temp:
        shutil.copytree(sys.argv[1], Path(temp) / "codedocs-csharp")
        handler = partial(SimpleHTTPRequestHandler, directory=temp)
        with ThreadingHTTPServer(("127.0.0.1", 0), handler) as server:
            threading.Thread(target=server.serve_forever, daemon=True).start()
            try:
                exercise(f"http://127.0.0.1:{server.server_port}/codedocs-csharp/")
            finally:
                server.shutdown()
