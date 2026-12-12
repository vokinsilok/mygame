#!/usr/bin/env python3
"""Временный read-only localhost просмотр design-gallery. Только whitelist, без API/директории проекта."""
from http.server import HTTPServer, BaseHTTPRequestHandler
from pathlib import Path
import mimetypes, threading
ROOT = Path(__file__).resolve().parent
ALLOWED = {'/design-gallery.html':'design-gallery.html','/':'design-gallery.html','/gallery.css':'gallery.css','/gallery.js':'gallery.js','/fonts/RobotoCondensed-Variable.ttf':'fonts/RobotoCondensed-Variable.ttf','/fonts/OFL.txt':'fonts/OFL.txt','/media/fp-existing.png':'media/fp-existing.png','/media/world-concept.png':'media/world-concept.png','/media/character-existing.png':'media/character-existing.png','/media/items-concept.png':'media/items-concept.png','/media/m700-existing.png':'media/m700-existing.png','/reference/trader-style-atlas.png':'reference/trader-style-atlas.png'}
class Handler(BaseHTTPRequestHandler):
    def do_GET(self):
        name = ALLOWED.get(self.path.split('?',1)[0])
        if name is None or not (ROOT/name).is_file(): self.send_error(404); return
        data=(ROOT/name).read_bytes(); self.send_response(200)
        self.send_header('Content-Type',mimetypes.guess_type(name)[0] or 'application/octet-stream')
        self.send_header('Cache-Control','no-store'); self.send_header('Content-Length',str(len(data)));self.end_headers();self.wfile.write(data)
    def log_message(self,*args): pass
HTTPServer.allow_reuse_address=True
server=HTTPServer(('127.0.0.1',6137),Handler)
threading.Timer(3600,server.shutdown).start()
print('UI DESIGN ONLY http://127.0.0.1:6137/design-gallery.html · loopback/read-only · max 60 min',flush=True)
try: server.serve_forever()
finally: server.server_close()
