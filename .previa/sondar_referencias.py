"""
Sonda (não é teste do produto): um escritório consegue criar linha PRÓPRIA apontando para um
registro de OUTRO escritório? Roda no Postgres local de teste (127.0.0.1:5433), com usuários
e escritórios criados na hora. Nunca aponte para o Supabase de verdade.
"""
import sys, uuid
import pg8000.native, pg8000.exceptions

sys.stdout.reconfigure(encoding='utf-8')

def conectar():
    return pg8000.native.Connection('postgres', host='127.0.0.1', port=5433)

def como(u):
    c = conectar()
    c.run("set role authenticated")
    c.run(f"select set_config('gea.usuario', '{u}', false)")
    return c

def tenta(con, sql, **kw):
    try:
        con.run(sql, **kw)
        return "PASSOU (furo)"
    except pg8000.exceptions.DatabaseError as e:
        d = e.args[0]
        return f"recusado {d.get('C')}"

a = conectar()
suf = uuid.uuid4().hex[:8]
u1 = a.run(f"insert into auth.users (email) values ('s1-{suf}@x.arq') returning id")[0][0]
u2 = a.run(f"insert into auth.users (email) values ('s2-{suf}@y.arq') returning id")[0][0]
c1, c2 = como(u1), como(u2)
e1 = c1.run("select criar_empresa('Sonda Um', 'Um')")[0][0]
e2 = c2.run("select criar_empresa('Sonda Dois', 'Dois')")[0][0]

proj1 = a.run("insert into projeto (empresa_id, nome, codigo) values (:e,'P1','P1') returning id", e=e1)[0][0]
col1 = a.run("select id from coluna where empresa_id = :e limit 1", e=e1)[0][0]
col2 = a.run("select id from coluna where empresa_id = :e limit 1", e=e2)[0][0]
tar1 = a.run("insert into tarefa (empresa_id, titulo, coluna_id) values (:e,'T1',:c) returning id", e=e1, c=col1)[0][0]
cont1 = a.run("insert into contato (empresa_id, nome) values (:e,'C1') returning id", e=e1)[0][0]

casos = [
    ("tarefa -> projeto alheio",
     "insert into tarefa (empresa_id, titulo, coluna_id, projeto_id) values (:e,'plantada',:c,:p)",
     dict(e=e2, c=col2, p=proj1)),
    ("tarefa -> coluna alheia",
     "insert into tarefa (empresa_id, titulo, coluna_id) values (:e,'plantada',:c)",
     dict(e=e2, c=col1)),
    ("registro_tempo -> tarefa alheia",
     "insert into registro_tempo (empresa_id, tarefa_id, usuario_id, inicio) values (:e,:t,:u,now())",
     dict(e=e2, t=tar1, u=u2)),
    ("checklist_item -> tarefa alheia",
     "insert into checklist_item (empresa_id, tarefa_id, texto) values (:e,:t,'x')",
     dict(e=e2, t=tar1)),
    ("projeto -> contato alheio",
     "insert into projeto (empresa_id, nome, codigo, contato_id) values (:e,'P2','P2',:c)",
     dict(e=e2, c=cont1)),
]
for nome, sql, kw in casos:
    print(f"{nome:36} {tenta(c2, sql, **kw)}")
