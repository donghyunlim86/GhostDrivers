# Builds the website in docs/ from site/page.html and site/strings/<language>.json.
# English goes to docs/index.html, every other language to docs/<code>/index.html.
# Run after changing the page or a translation: python tools/site.py
import json, os, re, html

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
SITE = "https://donghyunlim86.github.io/GhostDrivers/"
# file name in site/strings → (html lang, folder in docs/, pictures folder in docs/screens/ or "" for English ones)
LANGUAGES = [
    ("en", "en", "", ""), ("de", "de", "de", "de"), ("es", "es", "es", "es"), ("fr", "fr", "fr", "fr"),
    ("pt-BR", "pt-BR", "pt-br", "pt-br"), ("ru", "ru", "ru", "ru"), ("ja", "ja", "ja", "ja"), ("ko", "ko", "ko", "ko"),
    ("zh-Hans", "zh-Hans", "zh-hans", "zh-hans"), ("zh-Hant", "zh-Hant", "zh-hant", "zh-hant"),
]
GLOBE = ('<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.6"><circle cx="12" cy="12" r="9"/>'
         '<path d="M3 12h18M12 3c2.5 2.6 3.8 5.6 3.8 9s-1.3 6.4-3.8 9c-2.5-2.6-3.8-5.6-3.8-9S9.5 5.6 12 3z"/></svg>')
# On the English page only: send first-time visitors to their browser's language, unless they picked one before
REDIRECT = ("<script>(function(){try{if(localStorage.getItem('gd-lang'))return;"
            "var l=((navigator.languages&&navigator.languages[0])||navigator.language||'').toLowerCase();"
            "var m={de:'de',es:'es',fr:'fr',pt:'pt-br',ru:'ru',ja:'ja',ko:'ko'};"
            "var d=/^zh-(tw|hk|mo|hant)/.test(l)?'zh-hant':/^zh/.test(l)?'zh-hans':m[l.split('-')[0]];"
            "if(d)location.replace(d+'/');}catch(e){}})();</script>\n")

LOCALES = {"en": "en_US", "de": "de_DE", "es": "es_ES", "fr": "fr_FR", "pt-BR": "pt_BR", "ru": "ru_RU",
           "ja": "ja_JP", "ko": "ko_KR", "zh-Hans": "zh_CN", "zh-Hant": "zh_TW"}

def meta(url, lang, strings):
    # Address search engines should use, the preview shown when the link is shared, and what the app is
    title, text = html.escape(strings["title"]), html.escape(strings["description"])
    app = {"@context": "https://schema.org", "@type": "SoftwareApplication", "name": "Ghost Drivers",
           "operatingSystem": "Windows 10, Windows 11", "applicationCategory": "UtilitiesApplication",
           "description": strings["description"], "url": url, "inLanguage": lang, "image": SITE + "screens/home.webp",
           "downloadUrl": "https://github.com/donghyunlim86/GhostDrivers/releases/latest",
           "license": "https://opensource.org/licenses/MIT", "isAccessibleForFree": True,
           "offers": {"@type": "Offer", "price": "0", "priceCurrency": "USD"}}
    return "\n".join([
        '<link rel="canonical" href="%s">' % url,
        '<meta property="og:type" content="website">',
        '<meta property="og:site_name" content="Ghost Drivers">',
        '<meta property="og:title" content="%s">' % title,
        '<meta property="og:description" content="%s">' % text,
        '<meta property="og:url" content="%s">' % url,
        '<meta property="og:image" content="%sbanner.png">' % SITE,
        '<meta property="og:locale" content="%s">' % LOCALES[lang],
        '<meta name="twitter:card" content="summary_large_image">',
        '<script type="application/ld+json">%s</script>' % json.dumps(app, ensure_ascii=False).replace("</", "<\\/"),
    ])

def sitemap():
    # One entry per language, each listing the others, so search engines show the right page for each language
    links = "".join('\n    <xhtml:link rel="alternate" hreflang="%s" href="%s%s"/>' % (l, SITE, f + "/" if f else "")
                    for _, l, f, _ in LANGUAGES)
    urls = "".join("\n  <url>\n    <loc>%s%s</loc>%s\n  </url>" % (SITE, f + "/" if f else "", links) for _, _, f, _ in LANGUAGES)
    with open(os.path.join(ROOT, "docs", "sitemap.xml"), "w", encoding="utf-8", newline="\n") as out:
        out.write('<?xml version="1.0" encoding="UTF-8"?>\n<urlset xmlns="http://www.sitemaps.org/schemas/sitemap/0.9" '
                  'xmlns:xhtml="http://www.w3.org/1999/xhtml">%s\n</urlset>\n' % urls)
    print("docs/sitemap.xml")

def main():
    page = open(os.path.join(ROOT, "site", "page.html"), encoding="utf-8").read()
    english = json.load(open(os.path.join(ROOT, "site", "strings", "en.json"), encoding="utf-8"))
    names = {}
    for file, lang, folder, shots in LANGUAGES:
        names[file] = json.load(open(os.path.join(ROOT, "site", "strings", file + ".json"), encoding="utf-8"))["name"]
    for file, lang, folder, shots in LANGUAGES:
        strings = json.load(open(os.path.join(ROOT, "site", "strings", file + ".json"), encoding="utf-8"))
        missing = set(english) - set(strings)
        if missing: raise SystemExit("%s.json is missing %s" % (file, ", ".join(sorted(missing))))
        root = "../" if folder else ""
        values = dict(strings)
        if not lang.startswith(("ja", "zh")):   # phones hide the line breaks, so keep a space between the words
            values["h1"] = values["h1"].replace("<br>", " <br>")
        values["lang"] = lang
        values["root"] = root
        values["home"] = "./"
        values["shots"] = root + "screens/" + (shots + "/" if shots else "")
        values["redirect"] = "" if folder else REDIRECT
        values["alternates"] = "\n".join(
            '<link rel="alternate" hreflang="%s" href="%s%s">' % (l, SITE, f + "/" if f else "") for _, l, f, _ in LANGUAGES
        ) + '\n<link rel="alternate" hreflang="x-default" href="%s">' % SITE
        url = SITE + (folder + "/" if folder else "")
        values["alternates"] += "\n" + meta(url, lang, strings)
        links = "".join(
            '<a href="%s" hreflang="%s" lang="%s"%s>%s</a>' % (
                root + (f + "/" if f else ""), l, l, ' aria-current="page"' if f == folder else "", names[n])
            for n, l, f, _ in LANGUAGES)
        values["langmenu"] = ('<details class="lang"><summary aria-label="%s">%s%s</summary><div class="menu">%s</div></details>'
                              % (html.escape(strings["language"]), GLOBE, strings["name"], links))
        out = re.sub(r"{{(\w+)}}", lambda m: values[m.group(1)], page)
        target = os.path.join(ROOT, "docs", folder) if folder else os.path.join(ROOT, "docs")
        os.makedirs(target, exist_ok=True)
        with open(os.path.join(target, "index.html"), "w", encoding="utf-8", newline="\n") as f:
            f.write(out)
        print("docs/%sindex.html" % (folder + "/" if folder else ""))

main()
sitemap()
