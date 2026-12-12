#!/usr/bin/env python3
"""Собирает один автономный HTML из локальных исходников и лицензированного PT Sans."""
from pathlib import Path
import base64
import hashlib

folder = Path(__file__).resolve().parent
font = folder.parent / 'fonts/pt-sans/PT_Sans-Web-Regular.ttf'
font_data = font.read_bytes()
assert hashlib.sha256(font_data).hexdigest() == '9cc831490532009bae2b3ce0d39c62adfc889060beb421593bfd9d2396d0f10a'
font_css = "@font-face{font-family:'PT Sans';font-style:normal;font-weight:400;font-display:swap;src:url(data:font/ttf;base64," + base64.b64encode(font_data).decode() + ") format('truetype')}"
html = (folder / 'page.html').read_text()
html = html.replace('/*__FONT__*/', font_css).replace('/*__STYLE__*/', (folder / 'style.css').read_text()).replace('/*__SCRIPT__*/', (folder / 'preview.js').read_text())
(folder / 'index.html').write_text(html)
(folder / 'OFL.txt').write_bytes(font.with_name('OFL.txt').read_bytes())
print('Создан автономный локальный макет:', folder / 'index.html')
print('Размер:', len(html.encode()), 'байт; внешних ресурсов/запросов нет, connect-src none.')
