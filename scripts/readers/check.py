"""Exercise a real browser and, on Linux, the Orca speech pipeline."""
from functools import partial
from http.server import SimpleHTTPRequestHandler, ThreadingHTTPServer
from pathlib import Path
import re
import sys
import threading

from selenium import webdriver
from selenium.webdriver.common.by import By
from selenium.webdriver.common.keys import Keys
from selenium.webdriver.support.ui import WebDriverWait


def exercise(driver, base, speech):
    print(driver.capabilities["browserName"], driver.capabilities["browserVersion"], flush=True)
    wait = WebDriverWait(driver, 15)
    driver.get(base + "index.html")
    find = lambda selector: driver.find_element(By.CSS_SELECTOR, selector)
    box = find("#search")
    assert box.get_attribute("role") == "combobox"
    assert box.get_attribute("aria-expanded") == "false"
    box.click()
    if speech:
        def heard(pattern):
            for line in speech.read_text(errors="replace").splitlines():
                if "SPEECH OUTPUT" in line and re.search(pattern, line, re.I):
                    print(line[:220], flush=True)
                    return True
            return False
        wait.until(lambda d: heard("Search API"))
    box.send_keys("BaseService")
    wait.until(lambda d: box.get_attribute("aria-expanded") == "true")
    assert "BaseService" in find("#suggestions strong").text
    if speech:
        wait.until(lambda d: heard("results? available"))
    box.send_keys(Keys.ARROW_DOWN)
    wait.until(lambda d: box.get_attribute("aria-activedescendant"))
    assert find("#suggestions [aria-selected=true]").get_attribute("id") == box.get_attribute("aria-activedescendant")
    box.send_keys(Keys.ENTER)
    wait.until(lambda d: "/types/" in d.current_url)
    assert "BaseService" in find("main h1").text
    find("#filter").send_keys("Start")
    wait.until(lambda d: len([a for a in d.find_elements(By.CSS_SELECTOR, "article") if a.is_displayed()]) == 1)
    assert "Start" in find("article:not([hidden])").text
    driver.get(base + "search.html?q=kind%3Amethod+name%3A%2F%5EStop%24%2F")
    wait.until(lambda d: "Stop" in find("#matches").text)
    assert find("#result-count").get_attribute("role") == "status"
    print("PASS: keyboard search, suggestions, navigation, synchronized filters and regular expressions")


if __name__ == "__main__":
    handler = partial(SimpleHTTPRequestHandler, directory=sys.argv[1])
    with ThreadingHTTPServer(("127.0.0.1", 0), handler) as server:
        threading.Thread(target=server.serve_forever, daemon=True).start()
        if sys.platform == "darwin":
            browser = webdriver.Safari()
        else:
            options = webdriver.FirefoxOptions()
            options.set_preference("accessibility.force_disabled", -1)
            browser = webdriver.Firefox(options=options)
        with browser as driver:
            exercise(driver, f"http://127.0.0.1:{server.server_port}/",
                     Path(sys.argv[2]) if len(sys.argv) > 2 else None)
        server.shutdown()
