"""
Prova, contra um PostgreSQL de verdade, do SQL 58: conversas (chat geral, comentário de projeto e de
tarefa), com os escritórios isolados.

O que se prova:
  A. Todo o escritório lê as mensagens; outro escritório não vê nenhuma.
  B. Só o AUTOR escreve, edita e apaga a própria; nem o administrador mexe na de outra pessoa; ninguém
     apaga a linha de verdade.
  C. O que o autor pode mudar: só o texto. Escritório, conversa, autor e data não mudam; editar grava o
     `editada_em` (quem escreve é o servidor); apagar esvazia; mensagem apagada não volta.
  D. As regras do dado: texto obrigatório, tamanho, escopo coerente, data no futuro vira agora.
  E. Mensagem não aponta para projeto ou tarefa de outro escritório (a trava do 54).
  F. O marcador de leitura é de cada pessoa: ninguém vê nem grava o do outro.
  G. Com a conta em dois escritórios, a conversa de um não aparece no outro.
  H. Apagar o projeto leva as mensagens dele, com o aviso de remoção do sincronismo.
  I. As tabelas entram no sincronismo, e NENHUMA tem chave primária composta (a lição do SQL 56).

Como rodar (PostgreSQL de teste em 127.0.0.1:5433, ver C:\\Dev\\pg-teste):

    C:\\Dev\\pg-teste\\venv\\Scripts\\python.exe -I servidor\\teste_conversas.py

Cria os próprios usuários e escritórios (sufixo aleatório). NUNCA aponte para o Supabase de verdade.
"""
import json
import sys
import uuid
from pathlib import Path

import pg8000.native
import pg8000.exceptions

sys.stdout.reconfigure(encoding='utf-8')

falhas = []
def ok(caso, condicao, detalhe=""):
    print(f"  {'ok   ' if condicao else 'FALHA'} {caso}{('  -> ' + str(detalhe)) if detalhe else ''}")
    if not condicao:
        falhas.append(caso)

def conectar():
    return pg8000.native.Connection('postgres', host='127.0.0.1', port=5433)

def como(usuario_id, empresa=None):
    c = conectar()
    c.run("set role authenticated")
    c.run(f"select set_config('gea.usuario', '{usuario_id}', false)")
    if empresa is not None:
        c.run("select set_config('request.headers', :h, false)", h=json.dumps({"x-empresa": str(empresa)}))
    return c

def erro(con, sql, **kw):
    try:
        con.run(sql, **kw)
        return None
    except pg8000.exceptions.DatabaseError as e:
        d = e.args[0]
        return d if isinstance(d, dict) else {'C': '?', 'M': str(d)}

def codigo(e):
    return e['C'] if e else None

a = conectar()
suf = uuid.uuid4().hex[:8]

# ----------------------------------------------------------------- aplicar (e de novo: idempotente)
print("\n=== Aplicando o 58 (duas vezes) ===")
sql58 = (Path(__file__).parent / "58_conversas.sql").read_text(encoding="utf-8")
a.run(sql58)
a.run(sql58)
ok("rodar duas vezes não dá erro", True)

# ----------------------------------------------------------------- montagem
print("\n=== Montagem: dois escritórios; Ana (admin) e Caio no 1, Bia no 2 ===")
ana  = a.run(f"insert into auth.users (email) values ('ana-{suf}@c.arq') returning id")[0][0]
caio = a.run(f"insert into auth.users (email) values ('caio-{suf}@c.arq') returning id")[0][0]
bia  = a.run(f"insert into auth.users (email) values ('bia-{suf}@d.arq') returning id")[0][0]

c_ana = como(ana)
e1 = c_ana.run("select criar_empresa('Conversa Um', 'Ana')")[0][0]
cod = c_ana.run(f"select criar_convite('caio-{suf}@c.arq')")[0][0]
como(caio).run("select aceitar_convite(:c, 'Caio')", c=cod)
e2 = como(bia).run("select criar_empresa('Conversa Dois', 'Bia')")[0][0]

proj1 = a.run("insert into projeto (empresa_id, nome, codigo) values (:e,'P1','P1') returning id", e=e1)[0][0]
proj2 = a.run("insert into projeto (empresa_id, nome, codigo) values (:e,'P2','P2') returning id", e=e2)[0][0]
col1  = a.run("select id from coluna where empresa_id = :e limit 1", e=e1)[0][0]
col2  = a.run("select id from coluna where empresa_id = :e limit 1", e=e2)[0][0]
tar1  = a.run("insert into tarefa (empresa_id, titulo, coluna_id, projeto_id) values (:e,'T1',:c,:p) returning id", e=e1, c=col1, p=proj1)[0][0]
tar2  = a.run("insert into tarefa (empresa_id, titulo, coluna_id) values (:e,'T2',:c) returning id", e=e2, c=col2)[0][0]

def enviar(con, empresa, texto, autor, escopo='geral', projeto=None, tarefa=None, id=None):
    id = id or uuid.uuid4()
    con.run("insert into mensagem (id, empresa_id, escopo, projeto_id, tarefa_id, autor_id, texto) "
            "values (:i, :e, :s, :p, :t, :a, :x)", i=id, e=empresa, s=escopo, p=projeto, t=tarefa, a=autor, x=texto)
    return id

print("\n=== A. Todo o escritório lê; outro escritório não ===")
m1 = enviar(como(ana), e1, 'Bom dia, equipe', ana)
ok("a Ana escreve no chat geral", a.run("select count(*) from mensagem where id = :i", i=m1)[0][0] == 1)
ok("o Caio (mesmo escritório) lê", como(caio).run("select texto from mensagem where id = :i", i=m1) == [['Bom dia, equipe']])
ok("a Bia (outro escritório) não vê nenhuma", como(bia).run("select count(*) from mensagem")[0][0] == 0)
mp = enviar(como(caio), e1, 'Comentário no projeto', caio, 'projeto', projeto=proj1)
mt = enviar(como(caio), e1, 'Comentário na tarefa', caio, 'tarefa', tarefa=tar1)
ok("comentários de projeto e de tarefa funcionam", a.run("select count(*) from mensagem where escopo <> 'geral' and empresa_id = :e", e=e1)[0][0] == 2)

print("\n=== B. Só o autor escreve, edita e apaga ===")
e = erro(como(caio), "insert into mensagem (empresa_id, autor_id, texto) values (:e, :a, 'em nome da Ana')", e=e1, a=ana)
ok("não dá para escrever em nome de outra pessoa → 42501", codigo(e) == '42501', codigo(e))
e = erro(como(bia), "insert into mensagem (empresa_id, autor_id, texto) values (:e, :a, 'invasão')", e=e1, a=bia)
ok("nem em outro escritório → 42501", codigo(e) == '42501', codigo(e))
n = como(caio).run("update mensagem set texto = 'editado pelo Caio' where id = :i returning id", i=m1)
ok("o Caio não edita a mensagem da Ana", n == [] and a.run("select texto from mensagem where id = :i", i=m1)[0][0] == 'Bom dia, equipe')
e = erro(como(caio), "insert into mensagem (id, empresa_id, autor_id, texto) values (:i, :e, :a, 'pelo upsert') "
                    "on conflict (id) do update set texto = excluded.texto", i=m1, e=e1, a=caio)
ok("nem pelo caminho do aplicativo (upsert) → recusado", e is not None and a.run("select texto from mensagem where id = :i", i=m1)[0][0] == 'Bom dia, equipe', codigo(e))
n = como(ana).run("update mensagem set texto = 'a Ana mexendo na do Caio' where id = :i returning id", i=mp)
ok("a Ana, ADMINISTRADORA, também não edita a do Caio (decisão do dono: sem moderação)", n == [])
e = erro(como(ana), "delete from mensagem where id = :i", i=mp)
ok("ninguém apaga a linha de verdade → 42501", codigo(e) == '42501', codigo(e))

print("\n=== C. O que o autor pode mudar ===")
ok("antes de editar não há 'editada_em'", a.run("select editada_em from mensagem where id = :i", i=m1)[0][0] is None)
como(ana).run("update mensagem set texto = 'Bom dia, pessoal' where id = :i", i=m1)
ok("editar o texto grava 'editada_em' (o servidor escreve)", a.run("select editada_em is not null from mensagem where id = :i", i=m1)[0][0] is True)
for campo, valor in [("escopo", "'projeto'"), ("projeto_id", f"'{proj1}'"), ("autor_id", f"'{caio}'"),
                     ("criada_em", "now() - interval '3 days'"), ("empresa_id", f"'{e2}'")]:
    e = erro(como(ana), f"update mensagem set {campo} = {valor} where id = :i", i=m1)
    ok(f"o autor não muda {campo} → recusado", e is not None, codigo(e))
como(ana).run("update mensagem set apagada = true where id = :i", i=m1)
linha = a.run("select apagada, texto, mencoes from mensagem where id = :i", i=m1)[0]
ok("apagar marca 'apagada' e ESVAZIA o texto e as menções", linha == [True, '', ''], linha)
e = erro(como(ana), "update mensagem set apagada = false, texto = 'voltei' where id = :i", i=m1)
ok("mensagem apagada não volta → 42501", codigo(e) == '42501', codigo(e))
e = erro(como(ana), "update mensagem set texto = 'escrevendo na apagada' where id = :i", i=m1)
ok("nem recebe texto novo → 42501", codigo(e) == '42501', codigo(e))

print("\n=== D. As regras do dado ===")
e = erro(como(ana), "insert into mensagem (empresa_id, autor_id, texto) values (:e, :a, '   ')", e=e1, a=ana)
ok("texto vazio → 23514", codigo(e) == '23514', codigo(e))
e = erro(como(ana), "insert into mensagem (empresa_id, autor_id, texto) values (:e, :a, :t)", e=e1, a=ana, t='x' * 4001)
ok("texto com mais de 4000 caracteres → 23514", codigo(e) == '23514', codigo(e))
e = erro(como(ana), "insert into mensagem (empresa_id, escopo, tarefa_id, autor_id, texto) values (:e, 'projeto', :t, :a, 'x')", e=e1, t=tar1, a=ana)
ok("escopo 'projeto' sem projeto (com tarefa) → 23514", codigo(e) == '23514', codigo(e))
e = erro(como(ana), "insert into mensagem (empresa_id, escopo, projeto_id, tarefa_id, autor_id, texto) values (:e, 'tarefa', :p, :t, :a, 'x')", e=e1, p=proj1, t=tar1, a=ana)
ok("escopo 'tarefa' com os dois alvos → 23514", codigo(e) == '23514', codigo(e))
e = erro(como(ana), "insert into mensagem (empresa_id, escopo, autor_id, texto) values (:e, 'geral', :a, 'x') ", e=e1, a=ana)
ok("o chat geral sem alvo é válido", e is None)
como(ana).run("insert into mensagem (id, empresa_id, autor_id, texto, criada_em) values (gen_random_uuid(), :e, :a, 'do futuro', now() + interval '3 days')", e=e1, a=ana)
ok("data no futuro vira agora", a.run("select max(criada_em) <= now() + interval '1 minute' from mensagem where texto = 'do futuro' and empresa_id = :e", e=e1)[0][0] is True)

print("\n=== E. Não aponta para o escritório de fora (SQL 54) ===")
e = erro(como(ana), "insert into mensagem (empresa_id, escopo, projeto_id, autor_id, texto) values (:e, 'projeto', :p, :a, 'x')", e=e1, p=proj2, a=ana)
ok("comentário em projeto de outro escritório → 23503", codigo(e) == '23503', codigo(e))
e = erro(como(ana), "insert into mensagem (empresa_id, escopo, tarefa_id, autor_id, texto) values (:e, 'tarefa', :t, :a, 'x')", e=e1, t=tar2, a=ana)
ok("comentário em tarefa de outro escritório → 23503", codigo(e) == '23503', codigo(e))

print("\n=== F. O marcador de leitura é de cada pessoa ===")
lid = uuid.uuid4()
como(ana).run("insert into leitura_conversa (id, empresa_id, usuario_id, conversa, lida_ate) values (:i, :e, :u, 'geral', now())", i=lid, e=e1, u=ana)
ok("a Ana grava o próprio marcador", a.run("select count(*) from leitura_conversa where usuario_id = :u", u=ana)[0][0] == 1)
ok("o Caio não enxerga o marcador da Ana", como(caio).run("select count(*) from leitura_conversa")[0][0] == 0)
e = erro(como(ana), "insert into leitura_conversa (empresa_id, usuario_id, conversa) values (:e, :u, 'geral')", e=e1, u=caio)
ok("a Ana não grava marcador em nome do Caio → 42501", codigo(e) == '42501', codigo(e))
e = erro(como(ana), "insert into leitura_conversa (id, empresa_id, usuario_id, conversa, lida_ate) values (:i, :e, :u, 'geral', now() + interval '1 second') "
                    "on conflict (id) do update set lida_ate = excluded.lida_ate", i=lid, e=e1, u=ana)
ok("atualizar o marcador pelo upsert funciona", e is None, codigo(e))
e = erro(como(ana), "insert into leitura_conversa (empresa_id, usuario_id, conversa) values (:e, :u, 'geral')", e=e1, u=ana)
ok("um marcador só por pessoa e conversa → 23505", codigo(e) == '23505', codigo(e))
ok("a Bia não vê o marcador de ninguém", como(bia).run("select count(*) from leitura_conversa")[0][0] == 0)

print("\n=== G. Uma conta em dois escritórios ===")
cod2 = como(bia).run(f"select criar_convite('ana-{suf}@c.arq')")[0][0]
como(ana).run("select aceitar_convite(:c, 'Ana no Dois')", c=cod2)
enviar(como(ana, e2), e2, 'Mensagem só do escritório 2', ana)
no1 = [r[0] for r in como(ana, e1).run("select texto from mensagem")]
no2 = [r[0] for r in como(ana, e2).run("select texto from mensagem")]
ok("a Ana, no escritório 1, não vê a conversa do 2", 'Mensagem só do escritório 2' not in no1 and len(no1) > 0, no1)
ok("e, no 2, vê só a do 2", no2 == ['Mensagem só do escritório 2'], no2)
ok("sem dizer o escritório, não vê nada", como(ana).run("select count(*) from mensagem")[0][0] == 0)

print("\n=== H. Apagar o projeto e a tarefa leva as conversas deles ===")
a.run("delete from projeto where id = :p", p=proj1)
ok("apagar o projeto leva o comentário DO PROJETO", a.run("select count(*) from mensagem where id = :a", a=mp)[0][0] == 0)
ok("a tarefa sobrevive ao projeto (a chave solta, não apaga) e o comentário dela também",
   a.run("select count(*) from mensagem where id = :a", a=mt)[0][0] == 1)
a.run("delete from tarefa where id = :t", t=tar1)
ok("apagar a tarefa leva o comentário DELA", a.run("select count(*) from mensagem where id = :a", a=mt)[0][0] == 0)
ok("e o sincronismo foi avisado das duas remoções", a.run("select count(*) from removido where tabela = 'mensagem' and linha_id in (:a, :b)", a=mp, b=mt)[0][0] == 2)

print("\n=== I. Sincronismo e chaves ===")
tabs = {r[0] for r in como(ana, e1).run("select tabela from tabelas_com_mudanca('2100-01-01')")}
ok("tabelas_com_mudanca conhece as duas tabelas", {'mensagem', 'leitura_conversa'} <= tabs)
ok("e continua conhecendo as antigas (nenhuma se perdeu)", {'tarefa', 'projeto_fase', 'reuniao', 'sugestao_voto', 'removido'} <= tabs)
for tabela in ('mensagem', 'leitura_conversa'):
    pk = [r[0] for r in a.run(
        "select a.attname from pg_index i join pg_attribute a on a.attrelid = i.indrelid and a.attnum = any(i.indkey) "
        "where i.indrelid = :t::regclass and i.indisprimary", t=tabela)]
    ok(f"{tabela}: chave primária é só 'id' (composta criaria dois caminhos entre perfil e empresa: SQL 56/57)", pk == ['id'], pk)
ok("gatilho de atualização e de remoção instalados",
   a.run("select count(*) from information_schema.triggers where event_object_table = 'mensagem' and trigger_name in ('mensagem_marcar','mensagem_removido')")[0][0] >= 2)
ok("a trava de 'pai do mesmo escritório' foi instalada em mensagem",
   a.run("select count(*) from information_schema.triggers where event_object_table = 'mensagem' and trigger_name = 'conferir_pais_do_escritorio'")[0][0] >= 1)

# limpeza do que o teste criou e que sobra
a.run("delete from mensagem where empresa_id in (:a, :b)", a=e1, b=e2)

print()
if falhas:
    print(f"FALHARAM {len(falhas)}: " + "; ".join(falhas))
    sys.exit(1)
print("TODOS OS CASOS PASSARAM")
