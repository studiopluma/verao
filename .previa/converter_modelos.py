"""
Converte os campos [entre colchetes] dos modelos reais em campos {{...}} do motor de Documentos.
NÃO altera os originais: grava cópias em modelos-docx-reais/convertidos/ e uma folha de revisão.

Regra de ouro: na dúvida, o campo vira MANUAL (a pessoa digita ao gerar), com um nome descritivo.
Só vira campo do Verão (contato.*, escritorio.*, projeto.*, hoje.*) o que o sistema realmente sabe.
"""
import html, json, re, sys, zipfile
from pathlib import Path

sys.stdout.reconfigure(encoding='utf-8')

PASTA = Path(r'C:\Dev\GEA\modelos-docx-reais')
SAIDA = PASTA / 'convertidos'
SAIDA.mkdir(exist_ok=True)

K = lambda c: ('k', c)          # campo que o Verão já conhece
M = lambda n: ('m', n)          # campo manual (digitado ao gerar)
T = lambda t: ('t', t)          # texto fixo: tira os colchetes e deixa o texto
R = lambda t: ('r', t)          # troca o colchete por um trecho pronto

CONTRATO = [
    M('Número do contrato'),                                   # 1
    K('contato.nome'),                                         # 2
    M('Contratante - nacionalidade'),                          # 3
    M('Contratante - estado civil'),                           # 4
    M('Contratante - profissão'),                              # 5
    K('contato.documento'),                                    # 6
    M('Contratante - RG'),                                     # 7
    K('contato.endereco'),                                     # 8
    K('contato.email'),                                        # 9
    K('contato.telefone'),                                     # 10
    K('escritorio.nome'),                                      # 11
    R('inscrito(a) no CNPJ sob o nº {{escritorio.cnpj}}'),     # 12
    M('CAU - UF'),                                             # 13
    M('CAU - registro'),                                       # 14
    K('escritorio.endereco'),                                  # 15
    K('escritorio.email'),                                     # 16
    K('responsavel.nome'),                                     # 17
    M('Tipo de obra'),                                         # 18
    K('projeto.area_numero'),                                  # 19
    M('Endereço da obra'),                                     # 20
    M('Matrícula do imóvel'),                                  # 21
    M('Proprietário do imóvel'),                               # 22
    M('Município da obra (cidade/UF)'),                        # 23
    M('Prazo - levantamento e briefing (dias úteis)'),         # 24
    M('Prazo - estudo preliminar (dias úteis)'),               # 25
    M('Revisões - estudo preliminar'),                         # 26
    M('Prazo - anteprojeto (dias úteis)'),                     # 27
    M('Revisões - anteprojeto'),                               # 28
    M('Prazo - projeto legal (dias úteis)'),                   # 29
    M('Revisões - projeto legal'),                             # 30
    M('Prazo - projeto executivo (dias úteis)'),               # 31
    M('Revisões - projeto executivo'),                         # 32
    M('Prazo - interiores e marcenaria (dias úteis)'),         # 33
    M('Revisões - interiores e marcenaria'),                   # 34
    M('Vistas de renderização por ambiente'),                  # 35
    M('Prazo total do projeto (dias úteis)'),                  # 36
    M('Prazo para o contratante aprovar a etapa (dias úteis)'),# 37
    M('Silêncio do contratante para reprogramar (dias corridos)'),  # 38
    M('Valor da hora técnica (R$)'),                           # 39
    M('Valor total do contrato'),                              # 40
    M('Valor total do contrato.extenso'),                      # 41
    M('Forma de cobrança (por m² ou valor global)'),           # 42
    M('Parcela 1 - percentual'), M('Parcela 1 - valor (R$)'), M('Parcela 1 - forma de pagamento'),  # 43-45
    M('Parcela 2 - percentual'), M('Parcela 2 - valor (R$)'), M('Parcela 2 - forma de pagamento'),  # 46-48
    M('Parcela 3 - percentual'), M('Parcela 3 - valor (R$)'), M('Parcela 3 - forma de pagamento'),  # 49-51
    M('Parcela 4 - percentual'), M('Parcela 4 - valor (R$)'), M('Parcela 4 - forma de pagamento'),  # 52-54
    M('Parcela 5 - percentual'), M('Parcela 5 - valor (R$)'), M('Parcela 5 - forma de pagamento'),  # 55-57
    M('Valor total do contrato'),                              # 58
    M('Vencimento após a entrega da etapa (dias corridos)'),   # 59
    M('Multa por atraso (%)'),                                 # 60
    M('Juros de mora ao mês (%)'),                             # 61
    M('Índice de correção monetária por atraso'),              # 62
    M('Paralisação sem culpa da contratada, para reajuste (dias)'),  # 63
    M('Índice de reajuste (IPCA/INCC)'),                       # 64
    M('Validade da proposta (dias)'),                          # 65
    M('Cidade-sede da contratada'),                            # 66
    M('Reembolso por km (R$)'),                                # 67
    M('Prazo da nota fiscal após o pagamento (dias)'),         # 68
    M('Prazo do contratante para entregar documentos (dias úteis)'),  # 69
    T('Estrutural / fundações'), M('Responsável - estrutural e fundações'), M('Honorários - estrutural e fundações (R$)'),          # 70-72
    T('Hidrossanitário'), M('Responsável - hidrossanitário'), M('Honorários - hidrossanitário (R$)'),                               # 73-75
    T('Elétrico e iluminação'), M('Responsável - elétrico e iluminação'), M('Honorários - elétrico e iluminação (R$)'),             # 76-78
    T('Climatização / SPDA / automação'), M('Responsável - climatização, SPDA e automação'), M('Honorários - climatização, SPDA e automação (R$)'),  # 79-81
    T('Paisagismo'), M('Responsável - paisagismo'), M('Honorários - paisagismo (R$)'),                                              # 82-84
    T('Interiores e marcenaria'), M('Responsável - interiores e marcenaria'), M('Honorários - interiores e marcenaria (R$)'),       # 85-87
    M('Visitas técnicas mensais (acompanhamento de obra)'),    # 88
    M('Horas por visita (acompanhamento de obra)'),            # 89
    M('Valor do acompanhamento de obra (R$)'),                 # 90
    M('Cobrança do acompanhamento (mês ou visita)'),           # 91
    M('Horas de esclarecimento durante a obra'),               # 92
    M('Percentual adicional por aditivo (%)'),                 # 93
    M('Autorização de divulgação (opção)'),                    # 94
    M('Dias de acesso ao imóvel após a obra'),                 # 95
    M('Prazo para correções (dias úteis)'),                    # 96
    M('Declaração sobre uso de IA (opção)'),                   # 97
    M('Anos de sigilo após o término'),                        # 98
    M('E-mail do encarregado de dados'),                       # 99
    M('Aviso prévio de rescisão (dias)'),                      # 100
    M('Multa rescisória (%)'),                                 # 101
    M('Atraso de pagamento para rescisão (dias)'),             # 102
    M('Silêncio do contratante para rescisão (dias)'),         # 103
    M('Atraso da contratada para rescisão (dias úteis)'),      # 104
    M('Paralisação por culpa do contratante (dias)'),          # 105
    M('Paralisação para exigir quitação das etapas (dias)'),   # 106
    M('Silêncio após tentativas de contato (dias)'),           # 107
    M('Multa por infração (% do contrato)'),                   # 108
    M('Multa por uso indevido (%)'),                           # 109
    M('Prazo de negociação ou mediação (dias)'),               # 110
    M('Foro - cidade/UF'),                                     # 111
    M('Número de vias do contrato'),                           # 112
    K('escritorio.cidade'),                                    # 113
    K('hoje.dia'),                                             # 114
    K('hoje.mes'),                                             # 115
    K('hoje.ano'),                                             # 116
    K('contato.nome'),                                         # 117
    K('contato.documento'),                                    # 118
    M('Contratante 2 - nome'),                                 # 119
    M('Contratante 2 - CPF/CNPJ'),                             # 120
    K('escritorio.nome'),                                      # 121
    M('CAU - registro'),                                       # 122
    K('escritorio.cnpj'),                                      # 123
    M('Testemunha 1 - nome'), M('Testemunha 1 - CPF'),         # 124-125
    M('Testemunha 2 - nome'), M('Testemunha 2 - CPF'),         # 126-127
]

ANEXO = [
    M('Tipo de obra'),                                         # 128
    M('Endereço da obra'),                                     # 129
    M('Área do terreno'),                                      # 130
    K('projeto.area'),                                         # 131
    M('Número de pavimentos'),                                 # 132
    M('Programa de necessidades'),                             # 133
    M('Orçamento estimado da obra (R$)'),                      # 134
    M('Estilo e referências'),                                 # 135
    M('Entregáveis - estudo preliminar'),                      # 136
    M('Entregáveis - anteprojeto'),                            # 137
    M('Entregáveis - projeto legal'),                          # 138
    M('Entregáveis - projeto executivo'),                      # 139
    M('Entregáveis - interiores e marcenaria'),                # 140
    M('Entregáveis - projetos complementares'),                # 141
]

TRABALHOS = [
    ('01_Contrato_Projeto_Arquitetura_Modelo.docx', CONTRATO, 1),
    ('02_Anexo_I_Escopo_e_Entregaveis.docx', ANEXO, 1 + len(CONTRATO)),
]

PADRAO = re.compile(r'\[\[?[^\[\]<]{1,600}\]\]?')
SOMBRA = re.compile(r'<w:shd [^>]*FBE8B0[^>]*/>')


def converter(arq, mapa, primeiro_n):
    origem = PASTA / arq
    z = zipfile.ZipFile(origem)
    xml = z.read('word/document.xml').decode('utf-8')

    linhas = []
    contador = [0]

    def troca_run(m):
        run = m.group(0)
        mt = re.search(r'(<w:t[^>]*>)([^<]*)(</w:t>)', run)
        if not mt or '[' not in mt.group(2):
            return run

        def troca_campo(mc):
            i = contador[0]
            contador[0] += 1
            if i >= len(mapa):
                raise SystemExit(f'{arq}: mais colchetes do que o mapa previa (n={primeiro_n + i})')
            tipo, valor = mapa[i]
            original = html.unescape(mc.group(0))
            if tipo == 'k':
                novo = '{{' + valor + '}}'
            elif tipo == 'm':
                novo = '{{' + valor + '}}'
            elif tipo == 't':
                novo = html.escape(valor, quote=False)
            else:
                novo = valor
            linhas.append(dict(n=primeiro_n + i, arq=arq, original=original, tipo=tipo, destino=novo))
            return novo

        novo_texto = PADRAO.sub(troca_campo, mt.group(2))
        run = run[:mt.start(2)] + novo_texto + run[mt.end(2):]
        # o sombreado claro era a marca de "campo a preencher": no documento gerado não pode sobrar
        return SOMBRA.sub('', run)

    novo_xml = re.sub(r'<w:r>.*?</w:r>', troca_run, xml, flags=re.S)

    if contador[0] != len(mapa):
        raise SystemExit(f'{arq}: o mapa tem {len(mapa)} campos, mas o arquivo tem {contador[0]}')

    destino = SAIDA / arq
    with zipfile.ZipFile(destino, 'w', zipfile.ZIP_DEFLATED) as out:
        for item in z.infolist():
            dados = z.read(item.filename)
            if item.filename == 'word/document.xml':
                dados = novo_xml.encode('utf-8')
            out.writestr(item, dados)
    return linhas


todas = []
for arq, mapa, n0 in TRABALHOS:
    linhas = converter(arq, mapa, n0)
    todas += linhas
    print(f'{arq}: {len(linhas)} campos convertidos')

json.dump(todas, open(PASTA / 'convertidos' / 'mapa-de-campos.json', 'w', encoding='utf-8'), ensure_ascii=False, indent=1)
print('total:', len(todas))
