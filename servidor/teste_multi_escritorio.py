"""
Prova, contra um PostgreSQL de verdade, do SQL 56: UMA conta (mesmo e-mail e senha) em mais de um
escritório, com os escritórios COMPLETAMENTE isolados.

O que se prova:
  A. A pessoa tem um papel por escritório (administradora num, comum noutro) e um nome por escritório.
  B. Com o cabeçalho X-Empresa, ela vê SÓ o escritório pedido. Em todas as tabelas que o aplicativo usa.
  C. Sem cabeçalho e com dois escritórios: NADA (o servidor nunca adivinha). Com um escritório só: funciona
     como sempre (é o que mantém o aplicativo antigo funcionando).
  D. Cabeçalho de escritório de que ela NÃO participa, ou que não é um identificador: nada, e nada se grava.
  E. Quem tem um escritório só e manda o cabeçalho de outro: nada.
  F. Ninguém grava em `participacao` pelo aplicativo, e o papel não se muda por conta própria.
  G. Administrador de um escritório não manda no outro.
  H. Perfis e escritórios: lê os de que participa, nunca os de que não participa.
  I. A trava do SQL 54 (referência a registro de outro escritório) continua valendo com dois escritórios.
  J. Arquivos do Briefing (Storage): só as pastas dos escritórios de que participa.
  K. Correção à mão no SQL Editor (`perfil.admin`) continua refletindo na participação.
  L. Custo: uma consulta com muitas linhas não fica lenta.

Como rodar (PostgreSQL de teste em 127.0.0.1:5433, ver C:\\Dev\\pg-teste):

    C:\\Dev\\pg-teste\\venv\\Scripts\\python.exe -I servidor\\teste_multi_escritorio.py

Cria os próprios usuários e escritórios (sufixo aleatório). NUNCA aponte para o Supabase de verdade.
"""
import json
import sys
import time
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

def como(usuario_id, empresa=None, cabecalho_bruto=None):
    """Conexão no papel 'authenticated'. `empresa` vira o cabeçalho X-Empresa, como o aplicativo faz."""
    c = conectar()
    c.run("set role authenticated")
    c.run(f"select set_config('gea.usuario', '{usuario_id}', false)")
    if cabecalho_bruto is not None:
        c.run("select set_config('request.headers', :h, false)", h=json.dumps({"x-empresa": cabecalho_bruto}))
    elif empresa is not None:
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

def nomes(con, sql, **kw):
    return sorted(r[0] for r in con.run(sql, **kw))

a = conectar()
suf = uuid.uuid4().hex[:8]

# ----------------------------------------------------------------- montagem
print("\n=== Montagem: Ana (conta única) vai participar de dois escritórios ===")
ana  = a.run(f"insert into auth.users (email) values ('ana-{suf}@mp.arq') returning id")[0][0]
caio = a.run(f"insert into auth.users (email) values ('caio-{suf}@mp.arq') returning id")[0][0]
bia  = a.run(f"insert into auth.users (email) values ('bia-{suf}@outro.arq') returning id")[0][0]
duda = a.run(f"insert into auth.users (email) values ('duda-{suf}@terceiro.arq') returning id")[0][0]

# Escritório 1: Ana cria (administradora). Caio é convidado (comum), ANTES de a Ana ter dois escritórios.
c_ana = como(ana)
e1 = c_ana.run("select criar_empresa('Escritório Um', 'Ana Um')")[0][0]
cod = c_ana.run(f"select criar_convite('caio-{suf}@mp.arq')")[0][0]
como(caio).run("select aceitar_convite(:c, 'Caio Um')", c=cod)

# Escritório 2: Bia cria. Convida a ANA (que já tem conta e escritório).
c_bia = como(bia)
e2 = c_bia.run("select criar_empresa('Escritório Dois', 'Bia Dois')")[0][0]
cod2 = c_bia.run(f"select criar_convite('ana-{suf}@mp.arq')")[0][0]
e2_aceito = como(ana).run("select aceitar_convite(:c, 'Ana Dois')", c=cod2)[0][0]
ok("a conta que já tinha escritório aceita o convite de outro (antes: 'já pertence a um escritório')", e2_aceito == e2)

# Escritório 3: da Duda; a Ana NÃO participa.
c_duda = como(duda)
e3 = c_duda.run("select criar_empresa('Escritório Três', 'Duda Três')")[0][0]

print("\n=== A. Um papel e um nome por escritório ===")
part = {r[0]: r[1] for r in a.run("select empresa_id, admin from participacao where usuario_id = :u", u=ana)}
ok("Ana participa de dois escritórios", set(part) == {e1, e2}, part)
ok("é administradora no 1 e comum no 2", part.get(e1) is True and part.get(e2) is False, part)
ok("a pessoa existe uma vez só (perfil)", a.run("select count(*) from perfil where id = :u", u=ana)[0][0] == 1)
nomes_membro = {r[0]: r[1] for r in a.run("select empresa_id, nome from membro where usuario_id = :u", u=ana)}
ok("e tem um integrante em cada escritório, com o nome de cada um", nomes_membro == {e1: 'Ana Um', e2: 'Ana Dois'}, nomes_membro)
ok("o quadro do escritório novo nasceu com colunas", a.run("select count(*) from coluna where empresa_id = :e", e=e2)[0][0] == 3)

# Dados de exemplo em cada escritório.
c1 = como(ana, e1); c2 = como(ana, e2); c3 = como(duda, e3)
c1.run("insert into contato (empresa_id, nome) values (:e, 'Contato do Um')", e=e1)
p1 = c1.run("insert into projeto (empresa_id, nome, codigo) values (:e, 'Projeto Um', 'P1') returning id", e=e1)[0][0]
col1 = c1.run("select id from coluna where empresa_id = :e limit 1", e=e1)[0][0]
c1.run("insert into tarefa (empresa_id, titulo, coluna_id, projeto_id) values (:e, 'Tarefa Um', :c, :p)", e=e1, c=col1, p=p1)
c2.run("insert into contato (empresa_id, nome) values (:e, 'Contato do Dois')", e=e2)
p2 = c2.run("insert into projeto (empresa_id, nome, codigo) values (:e, 'Projeto Dois', 'P2') returning id", e=e2)[0][0]
col2 = c2.run("select id from coluna where empresa_id = :e limit 1", e=e2)[0][0]
c2.run("insert into tarefa (empresa_id, titulo, coluna_id, projeto_id) values (:e, 'Tarefa Dois', :c, :p)", e=e2, c=col2, p=p2)
c3.run("insert into contato (empresa_id, nome) values (:e, 'Contato do Três')", e=e3)

print("\n=== B. Com o cabeçalho, vê SÓ o escritório pedido ===")
for tabela, coluna_nome in [("contato", "nome"), ("projeto", "nome"), ("tarefa", "titulo"), ("coluna", "nome"), ("membro", "nome")]:
    v1 = nomes(como(ana, e1), f"select {coluna_nome} from {tabela}")
    v2 = nomes(como(ana, e2), f"select {coluna_nome} from {tabela}")
    ok(f"{tabela}: no escritório 1 vê só o 1 e no 2 só o 2",
       len(v1) > 0 and len(v2) > 0 and not (set(v1) & set(v2) - {'A fazer', 'Em andamento', 'Concluído'}), f"{v1} | {v2}")
ok("contatos: 1 vê 'Contato do Um'", nomes(como(ana, e1), "select nome from contato") == ['Contato do Um'])
ok("contatos: 2 vê 'Contato do Dois'", nomes(como(ana, e2), "select nome from contato") == ['Contato do Dois'])
ok("nunca vê o contato do escritório 3", 'Contato do Três' not in nomes(como(ana, e1), "select nome from contato") + nomes(como(ana, e2), "select nome from contato"))

print("\n=== C. Sem cabeçalho ===")
sem = como(ana)
ok("com dois escritórios e sem cabeçalho NÃO vê nada (nunca adivinha)", nomes(sem, "select nome from contato") == [])
e = erro(sem, "insert into contato (empresa_id, nome) values (:e, 'sem cabeçalho')", e=e1)
ok("e não grava nada → 42501", codigo(e) == '42501', codigo(e))
ok("com UM escritório só, sem cabeçalho, funciona como sempre (aplicativo antigo)",
   nomes(como(caio), "select nome from contato") == ['Contato do Um'])
ok("e o escritório ativo dele é o do 1", como(caio).run("select empresa_do_usuario()")[0][0] == e1)

print("\n=== D. Cabeçalho de escritório de que NÃO participa ===")
c_fora = como(ana, e3)
ok("pedir o escritório 3 não mostra nada", nomes(c_fora, "select nome from contato") == [])
e = erro(c_fora, "insert into contato (empresa_id, nome) values (:e, 'invasão')", e=e3)
ok("e não deixa gravar nele → 42501", codigo(e) == '42501', codigo(e))
ok("nem ler projeto, tarefa ou coluna dele",
   all(c_fora.run(f"select count(*) from {t}")[0][0] == 0 for t in ("projeto", "tarefa", "coluna", "membro")))
ok("cabeçalho que não é identificador: nada", nomes(como(ana, cabecalho_bruto="lixo"), "select nome from contato") == [])
ok("cabeçalho vazio com dois escritórios: nada", nomes(como(ana, cabecalho_bruto=""), "select nome from contato") == [])
ok("o escritório ativo para escritório alheio é nulo", c_fora.run("select empresa_do_usuario()")[0][0] is None)

print("\n=== E. Quem tem um escritório só e manda o cabeçalho de outro ===")
caio_falso = como(caio, e2)
ok("Caio (só no 1) pedindo o 2 não vê nada", nomes(caio_falso, "select nome from contato") == [])
ok("Caio pedindo o 1 vê o 1", nomes(como(caio, e1), "select nome from contato") == ['Contato do Um'])
e = erro(caio_falso, "insert into contato (empresa_id, nome) values (:e, 'x')", e=e2)
ok("e não grava no 2 → 42501", codigo(e) == '42501', codigo(e))

print("\n=== F. Ninguém mexe em participacao, nem no próprio papel ===")
for sql, kw, nome in [
    ("insert into participacao (usuario_id, empresa_id, admin) values (:u, :e, true)", dict(u=caio, e=e2), "inserir"),
    ("update participacao set admin = true where usuario_id = :u and empresa_id = :e", dict(u=ana, e=e2), "promover a si mesma"),
    ("delete from participacao where usuario_id = :u", dict(u=ana), "apagar"),
]:
    e = erro(como(ana, e2), sql, **kw)
    ok(f"authenticated não consegue {nome} em participacao", e is not None, codigo(e))
ok("e continua comum no 2", a.run("select admin from participacao where usuario_id = :u and empresa_id = :e", u=ana, e=e2)[0][0] is False)
e = erro(como(ana, e2), "update perfil set admin = true where id = :u", u=ana)
ok("nem pelo perfil (a coluna admin não tem UPDATE)", e is not None, codigo(e))

print("\n=== G. O papel é de cada escritório ===")
ok("no 1 ela é administradora", como(ana, e1).run("select usuario_e_admin()")[0][0] is True)
ok("no 2 ela é comum", como(ana, e2).run("select usuario_e_admin()")[0][0] is False)
ok("sem cabeçalho (dois escritórios) não é administradora de nada", como(ana).run("select usuario_e_admin()")[0][0] is False)
e = erro(como(ana, e2), f"select criar_convite('qualquer-{suf}@x.arq')")
ok("no 2 ela NÃO pode convidar (só administrador)", e is not None, (e or {}).get('M', '')[:60])
ok("no 1 ela pode convidar", erro(como(ana, e1), f"select criar_convite('novo-{suf}@x.arq')") is None)
ok("convites do 1 não aparecem no 2", a.run("select count(*) from convite where empresa_id = :e", e=e2)[0][0] == 1 and
   como(ana, e2).run("select count(*) from convite")[0][0] == 0)
e = erro(como(ana, e2), "select tornar_administrador(:u)", u=bia)
ok("comum no 2 não promove ninguém → recusado", e is not None)
como(bia, e2).run("select tornar_administrador(:u)", u=ana)
ok("a Bia (admin do 2) promove a Ana no 2", a.run("select admin from participacao where usuario_id = :u and empresa_id = :e", u=ana, e=e2)[0][0] is True)
ok("e a Ana continua administradora do 1 (papéis independentes)", a.run("select admin from participacao where usuario_id = :u and empresa_id = :e", u=ana, e=e1)[0][0] is True)
como(bia, e2).run("select remover_administrador(:u)", u=ana)
ok("a Bia tira o papel dela no 2", a.run("select admin from participacao where usuario_id = :u and empresa_id = :e", u=ana, e=e2)[0][0] is False)
ok("sem afetar o 1", a.run("select admin from participacao where usuario_id = :u and empresa_id = :e", u=ana, e=e1)[0][0] is True)
e = erro(como(bia, e2), "select tornar_administrador(:u)", u=caio)
ok("a Bia não promove quem não participa do escritório dela → 'não encontrada'", e is not None and 'não encontrada' in e['M'].lower(), (e or {}).get('M', '')[:60])
e = erro(como(ana, e2), "select aceitar_convite(:c, 'Ana de novo')", c=cod2)
ok("convite já usado ou participação repetida é recusado", e is not None, (e or {}).get('M', '')[:60])

print("\n=== H. Perfis e escritórios ===")
ok("no 1 vê Ana e Caio (colegas), não a Bia",
   nomes(como(ana, e1), "select nome from perfil") == sorted(['Ana Um', 'Caio Um']) or
   {r[0] for r in como(ana, e1).run("select id from perfil")} == {ana, caio})
ok("no 2 vê Ana e Bia, não o Caio", {r[0] for r in como(ana, e2).run("select id from perfil")} == {ana, bia})
ok("nunca vê o perfil da Duda (escritório 3)", duda not in {r[0] for r in como(ana, e1).run("select id from perfil")} | {r[0] for r in como(ana, e2).run("select id from perfil")})
nomes_emp = nomes(como(ana), "select nome from empresa")
ok("sem cabeçalho vê os NOMES dos seus dois escritórios (para a tela 'Qual escritório?')", nomes_emp == ['Escritório Dois', 'Escritório Um'], nomes_emp)
ok("e não vê o do 3", 'Escritório Três' not in nomes_emp)
ok("lista as próprias participações (sem cabeçalho) para escolher",
   {r[0] for r in como(ana).run("select empresa_id from participacao where usuario_id = auth.uid()")} == {e1, e2})
ok("colegas só aparecem na participação do escritório ativo",
   {r[0] for r in como(ana, e2).run("select usuario_id from participacao")} == {ana, bia})
ok("e ela edita o próprio nome", erro(como(ana, e1), "update perfil set nome = 'Ana Silva' where id = :u", u=ana) is None)
ok("mas não o de outra pessoa", como(ana, e1).run("update perfil set nome = 'Hackeado' where id = :u returning id", u=caio) == [])

print("\n=== I. A trava do 54 continua valendo com dois escritórios ===")
e = erro(como(ana, e1), "insert into tarefa (empresa_id, titulo, coluna_id, projeto_id) values (:e, 'cruzada', :c, :p)", e=e1, c=col1, p=p2)
ok("estando no 1, tarefa apontando para projeto do 2 → 23503", codigo(e) == '23503', codigo(e))
e = erro(como(ana, e2), "insert into tarefa (empresa_id, titulo, coluna_id, projeto_id) values (:e, 'cruzada', :c, :p)", e=e2, c=col2, p=p1)
ok("estando no 2, tarefa apontando para projeto do 1 → 23503", codigo(e) == '23503', codigo(e))

print("\n=== J. Arquivos do Briefing (Storage) ===")
try:
    for pasta in (e1, e2, e3):
        a.run("insert into storage.objects (bucket_id, name, owner) values ('briefing-arquivos', :n, null)", n=f"{pasta}/{suf}.txt")
    ver = lambda con: sorted(r[0].split('/')[0] for r in con.run("select name from storage.objects where bucket_id = 'briefing-arquivos' and name like :p", p=f"%{suf}.txt"))
    ok("Ana (1 e 2) vê as pastas do 1 e do 2", ver(como(ana)) == sorted([str(e1), str(e2)]), ver(como(ana)))
    ok("não a do 3", str(e3) not in ver(como(ana)))
    ok("Caio (só o 1) vê só a do 1", ver(como(caio)) == [str(e1)], ver(como(caio)))
    ok("a pasta do escritório 1 vale mesmo estando com o cabeçalho do 2 (participa dos dois)", str(e1) in ver(como(ana, e2)))
    a.run("delete from storage.objects where name like :p", p=f"%{suf}.txt")
except Exception as ex:
    ok("storage de teste disponível", False, str(ex)[:120])

print("\n=== K. Correção à mão no SQL Editor continua refletindo ===")
a.run("update perfil set admin = false where id = :u", u=ana)
ok("perfil.admin = false reflete na participação do escritório de ORIGEM", a.run("select admin from participacao where usuario_id = :u and empresa_id = :e", u=ana, e=e1)[0][0] is False)
ok("sem tocar no outro escritório", a.run("select admin from participacao where usuario_id = :u and empresa_id = :e", u=ana, e=e2)[0][0] is False)
a.run("update perfil set admin = true where id = :u", u=ana)
ok("e volta", a.run("select admin from participacao where usuario_id = :u and empresa_id = :e", u=ana, e=e1)[0][0] is True)
novo = a.run(f"insert into auth.users (email) values ('novo-{suf}@x.arq') returning id")[0][0]
a.run("insert into perfil (id, empresa_id, nome, email, admin) values (:u, :e, 'Novo', 'x', false)", u=novo, e=e3)
ok("perfil criado à mão ganha a participação sozinho", a.run("select count(*) from participacao where usuario_id = :u", u=novo)[0][0] == 1)

print("\n=== L. Custo: muitas linhas ===")
a.run("insert into tarefa (empresa_id, titulo, coluna_id) select :e, 'massa ' || g, :c from generate_series(1, 20000) g", e=e1, c=col1)
t0 = time.time()
n = como(ana, e1).run("select count(*) from tarefa")[0][0]
dt = time.time() - t0
ok(f"contar {n} tarefas pelo escritório ativo", n >= 20000 and dt < 3.0, f"{dt:.2f}s")
t0 = time.time()
como(ana, e2).run("select count(*) from tarefa")
ok("e o outro escritório continua ágil", time.time() - t0 < 3.0)
a.run("delete from tarefa where empresa_id = :e and titulo like 'massa %'", e=e1)

print()
if falhas:
    print(f"FALHARAM {len(falhas)}: " + "; ".join(falhas))
    sys.exit(1)
print("TODOS OS CASOS PASSARAM")
