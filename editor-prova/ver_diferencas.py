"""Mostra, elemento a elemento, o que mudou numa parte do .docx depois de passar pelo editor."""
import sys
import zipfile
import xml.etree.ElementTree as ET
from collections import Counter

sys.stdout.reconfigure(encoding='utf-8')


def nos(b):
    """Cada elemento vira (caminho de tags, atributos ordenados, texto)."""
    raiz = ET.fromstring(b)
    saida = []

    def ande(e, caminho):
        tag = e.tag.split('}')[-1]
        c = caminho + '/' + tag
        attrs = tuple(sorted((k.split('}')[-1], v) for k, v in e.attrib.items()))
        saida.append((c, attrs, (e.text or '').strip()))
        for f in e:
            ande(f, c)

    ande(raiz, '')
    return saida


def resumo(orig, novo, parte):
    a = nos(zipfile.ZipFile(orig).read(parte))
    b = nos(zipfile.ZipFile(novo).read(parte))
    ca, cb = Counter(a), Counter(b)
    so_a, so_b = ca - cb, cb - ca
    print(f'--- {parte}: {len(a)} elementos -> {len(b)}; só no original: {sum(so_a.values())}, só no salvo: {sum(so_b.values())}')
    # agrupa por caminho final para ficar legível
    tipos_a = Counter(c.split('/')[-1] for (c, _, _) in so_a.elements())
    tipos_b = Counter(c.split('/')[-1] for (c, _, _) in so_b.elements())
    print('   sumiram (por tipo):', dict(tipos_a.most_common(8)))
    print('   apareceram (por tipo):', dict(tipos_b.most_common(8)))
    for (c, at, tx), n in list(so_a.items())[:4]:
        print('   - orig:', c.split('/')[-1], dict(at), repr(tx[:40]))
    for (c, at, tx), n in list(so_b.items())[:4]:
        print('   + novo:', c.split('/')[-1], dict(at), repr(tx[:40]))


if __name__ == '__main__':
    for parte in sys.argv[3:]:
        resumo(sys.argv[1], sys.argv[2], parte)
