"""
Servidorzinho da PROVA do editor de .docx. Só aceita conexões deste computador (127.0.0.1).

  GET  /                  a página de prova
  GET  /app.js, /app.css  o que o esbuild gerou
  GET  /docs/<arquivo>    um modelo de modelos-docx-reais (somente leitura; nunca os 'convertidos')
  POST /salvar/<arquivo>  guarda o arquivo salvo pelo editor em editor-prova/saidas/

Não é parte do Verão.
"""
import http.server
import os
import re
import sys
from pathlib import Path
from urllib.parse import unquote

AQUI = Path(__file__).resolve().parent
DOCS = AQUI.parent / 'modelos-docx-reais'
SAIDAS = AQUI / 'saidas'
SAIDAS.mkdir(exist_ok=True)
NOME_VALIDO = re.compile(r'^[\w .\-]+\.docx$')


class H(http.server.BaseHTTPRequestHandler):
    def _enviar(self, codigo, tipo, corpo):
        self.send_response(codigo)
        self.send_header('Content-Type', tipo)
        self.send_header('Content-Length', str(len(corpo)))
        self.send_header('Cache-Control', 'no-store')
        self.end_headers()
        self.wfile.write(corpo)

    def do_GET(self):
        caminho = unquote(self.path.split('?')[0])
        if caminho == '/':
            return self._enviar(200, 'text/html; charset=utf-8', (AQUI / 'pagina' / 'index.html').read_bytes())
        if caminho in ('/app.js', '/app.css'):
            arq = AQUI / 'dist' / caminho[1:]
            if arq.exists():
                return self._enviar(200, 'text/javascript' if caminho.endswith('js') else 'text/css', arq.read_bytes())
        if caminho.startswith('/docs/'):
            nome = caminho[len('/docs/'):]
            if NOME_VALIDO.match(nome) and (DOCS / nome).is_file():
                return self._enviar(200, 'application/octet-stream', (DOCS / nome).read_bytes())
        self._enviar(404, 'text/plain', b'nao achei')

    def do_POST(self):
        caminho = unquote(self.path)
        if caminho.startswith('/salvar/'):
            nome = caminho[len('/salvar/'):]
            if NOME_VALIDO.match(nome):
                tamanho = int(self.headers.get('Content-Length', 0))
                (SAIDAS / nome).write_bytes(self.rfile.read(tamanho))
                return self._enviar(200, 'text/plain', b'ok')
        self._enviar(400, 'text/plain', b'recusado')

    def log_message(self, *a):
        pass


if __name__ == '__main__':
    porta = int(sys.argv[1]) if len(sys.argv) > 1 else 8765
    print(f'servidor da prova em http://127.0.0.1:{porta}/', flush=True)
    http.server.ThreadingHTTPServer(('127.0.0.1', porta), H).serve_forever()
