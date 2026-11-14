import re, sys, zipfile, json
sys.stdout.reconfigure(encoding='utf-8')

PASTA = r'C:\Dev\GEA\modelos-docx-reais'
ARQS = ['01_Contrato_Projeto_Arquitetura_Modelo.docx', '02_Anexo_I_Escopo_e_Entregaveis.docx']

def paragrafos(docx):
    x = zipfile.ZipFile(f'{PASTA}\\{docx}').read('word/document.xml').decode('utf8', 'ignore')
    for p in re.findall(r'<w:p[ >].*?</w:p>', x, re.S):
        yield ''.join(re.findall(r'<w:t[^>]*>([^<]*)</w:t>', p)).replace('&amp;', '&').replace('&lt;', '<').replace('&gt;', '>')

saida = []
n = 0
for arq in ARQS:
    for par in paragrafos(arq):
        for m in re.finditer(r'\[[^\]]{1,600}\]', par):
            n += 1
            ini = max(0, m.start() - 70)
            fim = min(len(par), m.end() + 50)
            saida.append(dict(n=n, arq=arq[:2], campo=m.group(0), antes=par[ini:m.start()], depois=par[m.end():fim]))

json.dump(saida, open(r'C:\Dev\GEA\.previa\inventario.json', 'w', encoding='utf-8'), ensure_ascii=False, indent=1)
print(len(saida), 'ocorrências')
for s in saida:
    print(f"{s['n']:>3} [{s['arq']}] ...{s['antes'][-55:]}«{s['campo']}»{s['depois'][:40]}")
