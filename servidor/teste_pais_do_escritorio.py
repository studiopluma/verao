"""
Prova, contra um PostgreSQL de verdade, do SQL 54 (toda referência aponta para um registro do MESMO
escritório).

  1. ANTES do 54, o defeito existe: o escritório 2 grava, com o próprio empresa_id, linhas que apontam
     para registros do escritório 1 (a sonda de 13/11, agora dentro do teste).
  2. DEPOIS do 54, todas essas gravações são recusadas com 23503 (o aplicativo desfaz e avisa).
  3. O que é legítimo continua passando: gravar dentro do próprio escritório, em lote com pai e filho
     juntos, pelo caminho do aplicativo (INSERT ... ON CONFLICT), e votar em sugestão de outro escritório.
  4. Linha antiga cruzada não impede editar o título, mas trocar a referência para outra de fora é recusado.

Como rodar (PostgreSQL de teste em 127.0.0.1:5433, ver C:\\Dev\\pg-teste):

    C:\\Dev\\pg-teste\\venv\\Scripts\\python.exe -I servidor\\teste_pais_do_escritorio.py

Cria os próprios usuários e escritórios (sufixo aleatório). NUNCA aponte para o Supabase de verdade.
"""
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

def como(u):
    c = conectar()
    c.run("set role authenticated")
    c.run(f"select set_config('gea.usuario', '{u}', false)")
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

# ---------------------------------------------------------------- montagem
print("\n=== Montagem: dois escritórios ===")
u1 = a.run(f"insert into auth.users (email) values ('p1-{suf}@um.arq') returning id")[0][0]
u2 = a.run(f"insert into auth.users (email) values ('p2-{suf}@dois.arq') returning id")[0][0]
c1, c2 = como(u1), como(u2)
e1 = c1.run("select criar_empresa('Pais Um', 'Um')")[0][0]
e2 = c2.run("select criar_empresa('Pais Dois', 'Dois')")[0][0]

proj1 = a.run("insert into projeto (empresa_id, nome, codigo) values (:e,'P1','P1') returning id", e=e1)[0][0]
col1  = a.run("select id from coluna where empresa_id = :e limit 1", e=e1)[0][0]
col2  = a.run("select id from coluna where empresa_id = :e limit 1", e=e2)[0][0]
tar1  = a.run("insert into tarefa (empresa_id, titulo, coluna_id) values (:e,'T1',:c) returning id", e=e1, c=col1)[0][0]
cont1 = a.run("insert into contato (empresa_id, nome) values (:e,'C1') returning id", e=e1)[0][0]
grupo1 = a.run("insert into modelo_grupo (empresa_id, nome) values (:e,'G1') returning id", e=e1)[0][0]
proj2 = a.run("insert into projeto (empresa_id, nome, codigo) values (:e,'P2','P2') returning id", e=e2)[0][0]

casos = [
    ("tarefa -> projeto de outro escritório",
     "insert into tarefa (empresa_id, titulo, coluna_id, projeto_id) values (:e,'plantada',:c,:p)",
     dict(e=e2, c=col2, p=proj1)),
    ("tarefa -> coluna de outro escritório",
     "insert into tarefa (empresa_id, titulo, coluna_id) values (:e,'plantada',:c)",
     dict(e=e2, c=col1)),
    ("tarefa -> dependência de outro escritório",
     "insert into tarefa (empresa_id, titulo, coluna_id, depende_de) values (:e,'plantada',:c,:d)",
     dict(e=e2, c=col2, d=tar1)),
    ("registro_tempo -> tarefa de outro escritório",
     "insert into registro_tempo (empresa_id, tarefa_id, usuario_id, inicio) values (:e,:t,:u,now())",
     dict(e=e2, t=tar1, u=u2)),
    ("checklist_item -> tarefa de outro escritório",
     "insert into checklist_item (empresa_id, tarefa_id, texto) values (:e,:t,'x')",
     dict(e=e2, t=tar1)),
    ("projeto -> contato de outro escritório",
     "insert into projeto (empresa_id, nome, codigo, contato_id) values (:e,'P3','P3',:c)",
     dict(e=e2, c=cont1)),
    ("reuniao -> projeto de outro escritório",
     "insert into reuniao (empresa_id, projeto_id) values (:e,:p)",
     dict(e=e2, p=proj1)),
    ("projeto_fase -> grupo de outro escritório",
     "insert into projeto_fase (empresa_id, projeto_id, grupo_id) values (:e,:p,:g)",
     dict(e=e2, p=proj2, g=grupo1)),
]

def apagar_plantadas():
    # Quem planta aqui é o escritório 2; o banco (superusuário) limpa o que passou.
    for t in ["registro_tempo", "checklist_item", "reuniao", "projeto_fase", "tarefa"]:
        a.run(f"delete from {t} where empresa_id = :e", e=e2)
    a.run("delete from projeto where empresa_id = :e and codigo = 'P3'", e=e2)

# ---------------------------------------------------------------- 1. antes do 54
print("\n=== 1. ANTES do 54: o defeito existe ===")
existe = a.run("select to_regproc('desinstalar_conferencia_de_pais')")[0][0]
if existe:
    a.run("select desinstalar_conferencia_de_pais()")
# Tabelas novas (52, 53) já tinham a conferência do pai na própria política: recusam com 42501 antes do 54.
JA_PROTEGIDAS = {"reuniao -> projeto de outro escritório", "projeto_fase -> grupo de outro escritório"}
for nome, sql, kw in casos:
    e = erro(c2, sql, **kw)
    if nome in JA_PROTEGIDAS:
        ok(f"sem o 54, {nome} já é recusado pela política da tabela (42501)", codigo(e) == '42501', codigo(e))
    else:
        ok(f"sem o 54, {nome} PASSA (o furo)", e is None, codigo(e))
apagar_plantadas()

# ---------------------------------------------------------------- 2. aplica o 54
print("\n=== 2. Aplicando o 54 ===")
sql54 = (Path(__file__).parent / "54_pais_do_mesmo_escritorio.sql").read_text(encoding="utf-8")
a.run(sql54)
a.run(sql54)   # idempotente: rodar de novo não pode dar erro
n = a.run("select count(distinct event_object_table) from information_schema.triggers where trigger_name = 'conferir_pais_do_escritorio'")[0][0]
ok("o gatilho foi instalado nas tabelas filhas", n >= 15, f"{n} tabelas")
ok("sugestao_voto ficou de fora de propósito",
   a.run("select count(*) from information_schema.triggers where trigger_name='conferir_pais_do_escritorio' and event_object_table='sugestao_voto'")[0][0] == 0)

# ---------------------------------------------------------------- 3. depois
print("\n=== 3. DEPOIS do 54: a referência cruzada é recusada ===")
for nome, sql, kw in casos:
    e = erro(c2, sql, **kw)
    esperado = {'42501'} if nome in JA_PROTEGIDAS else {'23503'}   # as duas camadas recusam; o que importa é recusar
    ok(f"{nome} → {'/'.join(sorted(esperado))}", codigo(e) in esperado, (e or {}).get('M', '')[:80])

n_plantadas = a.run("select count(*) from tarefa where empresa_id = :e and titulo = 'plantada'", e=e2)[0][0]
ok("e nenhuma linha plantada ficou gravada", n_plantadas == 0, n_plantadas)

print("\n=== 4. O que é legítimo continua passando ===")
e = erro(c2, "insert into tarefa (empresa_id, titulo, coluna_id, projeto_id) values (:e,'minha',:c,:p)", e=e2, c=col2, p=proj2)
ok("tarefa no próprio escritório", e is None, codigo(e))

# Pai e filho no MESMO comando (a dependência aponta para uma tarefa que nasce junto).
id_a, id_b = str(uuid.uuid4()), str(uuid.uuid4())
e = erro(c2,
         "insert into tarefa (id, empresa_id, titulo, coluna_id, depende_de) values "
         "(:b, :e, 'filha', :c, :a), (:a, :e, 'mae', :c, null)", a=id_a, b=id_b, e=e2, c=col2)
ok("lote com pai e filho no mesmo comando (a conferência é depois de gravar)", e is None, codigo(e))

# O caminho do aplicativo: upsert.
e = erro(c2,
         "insert into tarefa (id, empresa_id, titulo, coluna_id, projeto_id) values (:i,:e,'editada',:c,:p) "
         "on conflict (id) do update set titulo = excluded.titulo, projeto_id = excluded.projeto_id",
         i=id_a, e=e2, c=col2, p=proj2)
ok("upsert (INSERT ... ON CONFLICT) no próprio escritório", e is None, codigo(e))

e = erro(c2,
         "insert into tarefa (id, empresa_id, titulo, coluna_id, projeto_id) values (:i,:e,'editada',:c,:p) "
         "on conflict (id) do update set projeto_id = excluded.projeto_id",
         i=id_a, e=e2, c=col2, p=proj1)
ok("upsert que troca a referência para o escritório de fora → 23503", codigo(e) == '23503')

# Sugestões atravessam escritórios de propósito: votar na sugestão de outro continua valendo.
sug = c1.run("insert into sugestao (empresa_id, texto, autor_id) values (:e,'ideia', :u) returning id", e=e1, u=u1)[0][0]
e = erro(c2, "insert into sugestao_voto (id, empresa_id, sugestao_id, usuario_id, valor) values (gen_random_uuid(), :e,:s,:u,1)",
         e=e2, s=sug, u=u2)
ok("votar em sugestão de OUTRO escritório continua funcionando", e is None, codigo(e))

print("\n=== 5. Linha antiga cruzada ===")
a.run("alter table tarefa disable trigger conferir_pais_do_escritorio")
velha = a.run("insert into tarefa (empresa_id, titulo, coluna_id, projeto_id) values (:e,'velha',:c,:p) returning id",
              e=e2, c=col2, p=proj1)[0][0]
a.run("alter table tarefa enable trigger conferir_pais_do_escritorio")
e = erro(c2, "update tarefa set titulo = 'velha editada' where id = :i", i=velha)
ok("editar o título de linha antiga cruzada não é impedido", e is None, codigo(e))
proj1b = a.run("insert into projeto (empresa_id, nome, codigo) values (:e,'P1b','P1b') returning id", e=e1)[0][0]
e = erro(c2, "update tarefa set projeto_id = :p where id = :i", p=proj1b, i=velha)
ok("mas trocar para OUTRA referência de fora É recusado", codigo(e) == '23503')
e = erro(c2, "update tarefa set projeto_id = :p where id = :i", p=proj2, i=velha)
ok("e corrigir para o próprio escritório passa", e is None, codigo(e))

# ---------------------------------------------------------------- limpeza
apagar_plantadas()
a.run("delete from sugestao_voto where sugestao_id = :s", s=sug)
a.run("delete from sugestao where id = :s", s=sug)
a.run("delete from projeto where empresa_id = :e", e=e2)
a.run("delete from projeto where id = :p", p=proj1b)

print()
if falhas:
    print(f"FALHARAM {len(falhas)}: " + "; ".join(falhas))
    sys.exit(1)
print("TODOS OS CASOS PASSARAM")
