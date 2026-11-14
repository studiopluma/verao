import html, json, sys
from collections import Counter
sys.stdout.reconfigure(encoding='utf-8')

mapa = json.load(open(r'C:\Dev\GEA\modelos-docx-reais\convertidos\mapa-de-campos.json', encoding='utf-8'))
inv = {s['n']: s for s in json.load(open(r'C:\Dev\GEA\.previa\inventario.json', encoding='utf-8'))}

def nome(m):
    d = m['destino']
    if m['tipo'] in ('k', 'm'):
        return d[2:-2]
    return d

conta = Counter(m['tipo'] for m in mapa)
distintos_manuais = {nome(m).lower().replace('.extenso', '') for m in mapa if m['tipo'] == 'm'}

linhas = []
atual = None
for m in mapa:
    secao = 'Contrato' if m['arq'].startswith('01') else 'Anexo I - Escopo e entregáveis'
    if secao != atual:
        linhas.append(f'<tr class="sec"><td colspan="4">{html.escape(secao)}</td></tr>')
        atual = secao
    s = inv[m['n']]
    ctx = (f'…{html.escape(s["antes"][-60:])}<mark>{html.escape(s["campo"][:70])}</mark>{html.escape(s["depois"][:40])}…')
    if m['tipo'] == 'k':
        tipo, cls = 'o Verão preenche', 'k'
    elif m['tipo'] == 'm':
        tipo, cls = 'a pessoa digita', 'm'
    elif m['tipo'] == 't':
        tipo, cls = 'texto fixo', 't'
    else:
        tipo, cls = 'texto + dado do Verão', 'k'
    linhas.append(
        f'<tr class="{cls}"><td>{m["n"]}</td><td>{ctx}</td><td><b>{html.escape(nome(m))}</b></td><td>{tipo}</td></tr>')

pagina = f'''<!doctype html><html lang="pt-BR"><head><meta charset="utf-8">
<title>Revisão dos campos dos modelos</title>
<style>
 body{{font:14px/1.45 system-ui,Segoe UI,sans-serif;margin:24px;color:#24201d;background:#fffdf9}}
 h1{{font-size:20px;margin:0 0 6px}} p{{max-width:880px}}
 table{{border-collapse:collapse;width:100%;margin-top:14px}}
 td{{border-bottom:1px solid #e8e0d6;padding:6px 8px;vertical-align:top}}
 tr.sec td{{background:#a65c45;color:#fff;font-weight:700;padding:8px}}
 tr.k td:last-child{{color:#2d6a4f;font-weight:600}} tr.m td:last-child{{color:#8a5a00}} tr.t td:last-child{{color:#666}}
 mark{{background:#fbe8b0;padding:0 2px}} td:first-child{{color:#999;width:34px}}
 .res{{display:flex;gap:12px;margin:12px 0}} .res div{{border:1px solid #e8e0d6;border-radius:10px;padding:10px 14px;background:#fff}}
 .res b{{font-size:22px;display:block}}
</style></head><body>
<h1>Revisão dos campos dos seus modelos de contrato</h1>
<p>Cada linha é um trecho que estava <mark>entre colchetes</mark> no seu Word. A coluna <b>Vira</b> é o nome do campo
que o Verão vai usar. Onde diz <b>o Verão preenche</b>, o dado vem do cadastro (cliente, escritório, projeto, data).
Onde diz <b>a pessoa digita</b>, o Verão pergunta ao gerar o documento. Se um nome estiver ruim, ou se algo que
está como "digita" deveria vir do sistema (ou o contrário), anote o número da linha e me diga.</p>
<div class="res">
 <div><b>{conta['k'] + conta['r']}</b>o Verão preenche</div>
 <div><b>{len(distintos_manuais)}</b>a pessoa digita<br>(nomes diferentes)</div>
 <div><b>{conta['t']}</b>textos fixos</div>
 <div><b>{len(mapa)}</b>trechos no total</div>
</div>
<table>{''.join(linhas)}</table>
</body></html>'''

destino = r'C:\Dev\GEA\modelos-docx-reais\convertidos\campos-para-revisar.html'
open(destino, 'w', encoding='utf-8').write(pagina)
print(destino)
print('resumo:', dict(conta), '| manuais distintos:', len(distintos_manuais))
