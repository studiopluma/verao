"""
Compara um .docx ORIGINAL com o mesmo .docx depois de passar pelo editor (aberto e salvo).
Diz, parte por parte do pacote Word, o que ficou igual e o que mudou, e resume as mudanças do texto.
Uso: python comparar_pacotes.py original.docx salvo.docx [--mostrar-texto]
"""
import re
import sys
import zipfile
import xml.etree.ElementTree as ET
from collections import Counter

sys.stdout.reconfigure(encoding='utf-8')

W = '{http://schemas.openxmlformats.org/wordprocessingml/2006/main}'


def canon(b):
    try:
        return ET.canonicalize(b.decode('utf-8-sig'), strip_text=False)
    except Exception:
        return None


def tags(b):
    try:
        return Counter(e.tag.split('}')[-1] for e in ET.fromstring(b).iter())
    except Exception:
        return Counter()


def paragrafos(b):
    raiz = ET.fromstring(b)
    saida = []
    for p in raiz.iter(W + 'p'):
        saida.append(''.join(t.text or '' for t in p.iter(W + 't')))
    return saida


def comparar(orig, novo, mostrar_texto=False):
    zo, zn = zipfile.ZipFile(orig), zipfile.ZipFile(novo)
    no, nn = {i.filename for i in zo.infolist()}, {i.filename for i in zn.infolist()}
    print(f'partes: original {len(no)}, salvo {len(nn)}')
    if no - nn: print('  SUMIRAM:', sorted(no - nn))
    if nn - no: print('  NOVAS:', sorted(nn - no))

    iguais, equiv, diferentes = [], [], []
    for nome in sorted(no & nn):
        a, b = zo.read(nome), zn.read(nome)
        if a == b:
            iguais.append(nome)
        elif nome.endswith(('.xml', '.rels')) and canon(a) is not None and canon(a) == canon(b):
            equiv.append(nome)
        else:
            diferentes.append(nome)
    print(f'  idênticas byte a byte: {len(iguais)} | XML equivalente: {len(equiv)} | DIFERENTES: {len(diferentes)}')
    for n in diferentes:
        print('   ~', n)

    midia = [n for n in no if n.startswith('word/media/')]
    print('  imagens (word/media):', len(midia), '| todas byte a byte iguais:',
          all(n in nn and zo.read(n) == zn.read(n) for n in midia))

    if 'word/document.xml' in diferentes:
        a, b = zo.read('word/document.xml'), zn.read('word/document.xml')
        ta, tb = tags(a), tags(b)
        chaves = ['p', 'r', 't', 'tbl', 'tr', 'tc', 'drawing', 'sectPr', 'headerReference', 'footerReference',
                  'numPr', 'shd', 'highlight', 'hyperlink', 'bookmarkStart', 'br']
        dif = {k: (ta[k], tb[k]) for k in chaves if ta[k] != tb[k]}
        print('  elementos do documento (original, salvo) que mudaram de quantidade:', dif or 'nenhum')
        pa, pb = paragrafos(a), paragrafos(b)
        print(f'  parágrafos: {len(pa)} -> {len(pb)}')
        if '\n'.join(pa) == '\n'.join(pb):
            print('  TEXTO: idêntico, parágrafo a parágrafo')
        else:
            n = 0
            for i, (x, y) in enumerate(zip(pa, pb)):
                if x != y:
                    n += 1
                    if mostrar_texto and n <= 8:
                        print(f'   #{i}: «{x[:90]}» -> «{y[:90]}»')
            print(f'  TEXTO: {n} parágrafos diferentes')
    return len(no - nn), len(diferentes)


if __name__ == '__main__':
    comparar(sys.argv[1], sys.argv[2], '--mostrar-texto' in sys.argv)
