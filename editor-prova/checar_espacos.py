"""Procura trechos de texto com espaço no começo/fim SEM xml:space="preserve" (o Word apagaria esses espaços)."""
import sys
import zipfile
import xml.etree.ElementTree as ET

sys.stdout.reconfigure(encoding='utf-8')
XML_SPACE = '{http://www.w3.org/XML/1998/namespace}space'
W = '{http://schemas.openxmlformats.org/wordprocessingml/2006/main}'


def perigosos(docx):
    z = zipfile.ZipFile(docx)
    total, ruins = 0, []
    for nome in z.namelist():
        if not (nome.startswith('word/') and nome.endswith('.xml')):
            continue
        try:
            raiz = ET.fromstring(z.read(nome))
        except ET.ParseError:
            continue
        for e in raiz.iter():
            if e.tag in (W + 't', W + 'instrText', W + 'delText'):
                texto = e.text or ''
                if texto != texto.strip():
                    total += 1
                    if e.get(XML_SPACE) != 'preserve':
                        ruins.append((nome, texto))
    return total, ruins


if __name__ == '__main__':
    for arq in sys.argv[1:]:
        total, ruins = perigosos(arq)
        print(f'{arq}: {total} trechos com espaço nas pontas; SEM preserve (perigosos): {len(ruins)}')
        for nome, t in ruins[:6]:
            print('   ', nome, repr(t))
