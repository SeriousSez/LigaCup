"""Check rendered THEME1 colours and reflow against the isolated local review host."""
import importlib.util
import os
import secrets
from pathlib import Path

from playwright.sync_api import expect

spec = importlib.util.spec_from_file_location('fixture', Path(__file__).with_name('review-liga4.py'))
base = importlib.util.module_from_spec(spec)
spec.loader.exec_module(base)

SIZES = [(1366, 768), (320, 568), (360, 640), (375, 667), (390, 844),
         (844, 390), (768, 1024), (1024, 768), (1920, 1080)]


def luminance(rgb):
    def linear(channel):
        c = channel / 255
        return c / 12.92 if c <= .04045 else ((c + .055) / 1.055) ** 2.4

    return sum(weight * linear(value) for weight, value in zip((.2126, .7152, .0722), rgb))


def check_ratio(name, foreground, background, minimum=4.5):
    dark, light = sorted([luminance(foreground), luminance(background)])
    ratio = (light + .05) / (dark + .05)
    print(name, round(ratio, 2))
    assert ratio >= minimum, (name, foreground, background, ratio)


def color(page, selector, prop='color'):
    # Resolve custom properties and browser colour spaces to opaque sRGB.
    return page.locator(selector).first.evaluate("""(element, prop) => {
        const value = getComputedStyle(element).getPropertyValue(prop).trim()
        if (!CSS.supports('color', value)) throw Error('Expected a CSS colour for ' + prop)
        const ctx = document.createElement('canvas').getContext('2d')
        ctx.fillStyle = value
        ctx.fillRect(0, 0, 1, 1)
        const [r, g, b, a] = ctx.getImageData(0, 0, 1, 1).data
        if (a !== 255) throw Error('Measure an opaque background for ' + prop)
        return [r, g, b]
    }""", prop)


def run(pw, password, _):
    with pw.chromium.launch(channel='msedge') as browser:
        base.seed(browser.new_context(), password, None)
        page = browser.new_page(reduced_motion='reduce', timezone_id='Europe/Copenhagen')
        page.goto(base.WEB)
        page.locator('app-tournament-card').first.wait_for()
        forest = color(page, '.site-header', 'background-color')
        pitch = color(page, ':root', '--pitch')
        lime = color(page, '.hero em')
        assert (forest, pitch, lime) == ([16, 43, 32], [40, 93, 54], [198, 250, 87])
        check_ratio('navigation', color(page, '#site-nav a'), forest)
        check_ratio('slogan', color(page, '.hero h1'), pitch)
        check_ratio('emphasis', lime, pitch)
        check_ratio('supporting text', color(page, '.copy p'), pitch)
        check_ratio('primary action', color(page, '.hero .primary'), color(page, '.hero .primary', 'background-color'))
        check_ratio('guide edges', lime, forest, 3)
        check_ratio('disabled label', color(page, ':root', '--disabled-ink'), color(page, ':root', '--disabled-fill'))
        for lang, slogan in [('da', 'Hvor fodboldglæden vinder'), ('en', 'Where the joy of football wins')]:
            if lang == 'en':
                page.locator('.bar .lang').click()
            expect(page.locator('.hero h1')).to_have_attribute('lang', lang)
            assert ' '.join(page.locator('.hero h1').inner_text().split()) == slogan
            for w, h in SIZES:
                page.set_viewport_size(dict(width=w, height=h))
                page.wait_for_function("""async () => {
                    await document.fonts.ready
                    await new Promise(resolve => requestAnimationFrame(() => requestAnimationFrame(resolve)))
                    const bar = document.querySelector('.site-header .bar')
                    return document.documentElement.scrollWidth <= innerWidth && bar.scrollWidth <= bar.clientWidth &&
                      [...document.querySelectorAll('.hero h1 span')].every(e => {
                        const range = document.createRange()
                        range.selectNodeContents(e)
                        const r = range.getBoundingClientRect()
                        return r.left >= 0 && r.right <= innerWidth && e.scrollWidth <= e.clientWidth + 1
                      })
                }""", timeout=3500)
                if page.locator('.bar .menu').is_visible():
                    page.locator('.bar .menu').click()
                    box = page.locator('nav.open').bounding_box()
                    assert box['y'] + box['height'] <= h + 1 and box['width'] <= w, (w, h, box)
                    page.locator('.bar .menu').click()
            print(lang, 'home and menu passed', len(SIZES), 'sizes')
        page.locator('.hero .primary').click()
        search = page.locator('input[type=search]')
        expect(search).to_be_visible()
        sage = color(page, 'body', 'background-color')
        check_ratio('search border', color(page, 'input[type=search]', 'border-top-color'), sage, 3)
        search.focus()
        expect(search).to_have_css('outline-style', 'solid')
        check_ratio('search focus', color(page, 'input[type=search]', 'outline-color'), sage, 3)
        current = '.periods [aria-pressed=true]'
        check_ratio('selected period', color(page, current), color(page, current, 'background-color'))
        print('Passed in Edge', browser.version)


if __name__ == '__main__':
    base.OUT = Path(os.environ.get('LIGACUP_REVIEW_OUTPUT', base.ROOT/'artifacts/transient/THEME1/verified'))/'theme'
    base.OUT.mkdir(parents=True, exist_ok=True)
    base.WEB, base.API = 'http://127.0.0.1:42789', 'http://127.0.0.1:52789'
    base.ThreadingHTTPServer.request_queue_size = 64
    os.environ.setdefault('LIGACUP_REVIEW_WEB_DIST', str(base.OUT.parent/'candidate/browser'))
    os.environ.update(Jwt__Key=secrets.token_hex(32), Email__ExternalDelivery='false',
                      Accounts__Enabled='true', Registration__Public='true')
    base.main(run, with_media=False)
