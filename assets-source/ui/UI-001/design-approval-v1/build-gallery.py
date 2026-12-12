#!/usr/bin/env python3
"""Сборка только read-only дизайн-галереи, без продукта/Unity/серверных действий."""
from pathlib import Path
import json
root=Path(__file__).resolve().parent
catalog=json.loads((root/'screen-catalog.json').read_text())
js=(root/'gallery-source.js').read_text().replace('/*__CATALOG__*/',json.dumps(catalog,ensure_ascii=False)).replace('/*__FIXTURES__*/',(root/'fixture-source.js').read_text())
js=js.replace('/*__MORE_SCREENS__*/',(root/'more-screens.js').read_text() if (root/'more-screens.js').exists() else '')
(root/'gallery.js').write_text(js)
page=(root/'design-gallery.html').read_text()
if '<!--SYMBOLS-->' in page:
 page=page.replace('<!--SYMBOLS-->',(root/'symbols.html').read_text());(root/'design-gallery.html').write_text(page)
elif 'class="symbol-library"' not in page:
 page=page.replace('<body>','<body>'+ (root/'symbols.html').read_text());(root/'design-gallery.html').write_text(page)
print('Design-only gallery:',len(catalog),'экранов в каталоге, ожидается визуальный просмотр.')
