"""Exercise a real browser and, on Linux, the Orca speech pipeline."""
from functools import partial
from http.server import SimpleHTTPRequestHandler, ThreadingHTTPServer
from pathlib import Path
import subprocess
import time
import sys
import threading

from selenium import webdriver
from selenium.webdriver.common.by import By
from selenium.webdriver.common.keys import Keys
from selenium.webdriver.support.ui import WebDriverWait


def exercise(driver, base, with_reader):
    print(driver.capabilities["browserName"], driver.capabilities["browserVersion"], flush=True)
    wait = WebDriverWait(driver, 15)
    driver.get(base + "index.html")
    find = lambda selector: driver.find_element(By.CSS_SELECTOR, selector)
    box = find("#search")
    assert box.get_attribute("role") == "combobox"
    assert box.get_attribute("aria-expanded") == "false"
    if with_reader:
        # Give the browser window AT-SPI focus before traversing the page.
        time.sleep(4)
        subprocess.run(["xdotool", "key", "ctrl+l"], check=True)
        time.sleep(1)
        subprocess.run(["xdotool", "key", "Escape"], check=True)
        # Exercise native keyboard events as well as the WebDriver interaction.
        subprocess.run(["xdotool", "key", "F6"], check=True)
        time.sleep(1)
    box.click()
    if with_reader:
        time.sleep(2)
    if with_reader:
        subprocess.run(["xdotool", "type", "--delay", "50", "BaseService"], check=True)
    else:
        box.send_keys("BaseService")
    wait.until(lambda d: box.get_attribute("aria-expanded") == "true")
    assert "BaseService" in find("#suggestions strong").text
    if with_reader:
        time.sleep(2)
    box.send_keys(Keys.ARROW_DOWN)
    wait.until(lambda d: box.get_attribute("aria-activedescendant"))
    assert find("#suggestions [aria-selected=true]").get_attribute("id") == box.get_attribute("aria-activedescendant")
    if with_reader:
        time.sleep(1)
    box.send_keys(Keys.ENTER)
    wait.until(lambda d: "/types/" in d.current_url)
    wait.until(lambda d: d.execute_script(
        "return document.querySelector('main h1')?.textContent.includes('BaseService') && !!document.querySelector('#filter')"))
    find("#filter").send_keys("Start")
    wait.until(lambda d: len(d.find_elements(By.CSS_SELECTOR, "article:not([hidden])")) == 1)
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
                     "--orca" in sys.argv)
        server.shutdown()
