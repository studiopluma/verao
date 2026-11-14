"""Compara, pixel a pixel, os PDFs que o WORD gerou do original e do arquivo salvo pelo editor."""
import sys
import fitz  # PyMuPDF

sys.stdout.reconfigure(encoding='utf-8')
PASTA = r'C:\Dev\GEA\editor-prova\word-pdf'


def paginas(nome, dpi=110):
    doc = fitz.open(f'{PASTA}\\{nome}.pdf')
    return [p.get_pixmap(dpi=dpi, alpha=False) for p in doc]


def diferenca(a, b):
    if (a.width, a.height) != (b.width, b.height):
        return None
    sa, sb = a.samples, b.samples
    return sum(1 for x, y in zip(sa, sb) if x != y) if sa != sb else 0


for n in ('00', '01', '02'):
    o, s = paginas('original-' + n), paginas('salvo-' + n)
    difs = [diferenca(x, y) for x, y in zip(o, s)]
    print(f'{n}: páginas original={len(o)} salvo={len(s)} | bytes diferentes por página: {difs}'
          + ('  -> IDÊNTICAS PIXEL A PIXEL' if len(o) == len(s) and all(d == 0 for d in difs) else ''))

# o editado: quais páginas mudam em relação ao original (esperado: só as que tinham as 2 edições)
o, e = paginas('original-01'), paginas('editado-01')
difs = [diferenca(x, y) for x, y in zip(o, e)]
print('01 editado: páginas', len(o), '->', len(e), '| diferem:', [i + 1 for i, d in enumerate(difs) if d != 0], '| tamanhos:', difs)
for i in (0, 1):
    pass
fitz.open(f'{PASTA}\\editado-01.pdf')[0].get_pixmap(dpi=80).save(f'{PASTA}\\editado-01-pagina1.png')
fitz.open(f'{PASTA}\\original-01.pdf')[0].get_pixmap(dpi=80).save(f'{PASTA}\\original-01-pagina1.png')
