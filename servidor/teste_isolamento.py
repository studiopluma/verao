import pg8000.native

falhas = []
def ok(caso, condicao, detalhe=""):
    print(f"  {'ok   ' if condicao else 'FALHA'} {caso}{('  -> ' + detalhe) if detalhe else ''}")
    if not condicao:
        falhas.append(caso)

def admin():
    return pg8000.native.Connection('postgres', host='127.0.0.1', port=5433)

def como(usuario_id):
    """Conexão no papel 'authenticated', como o aplicativo faria."""
    c = pg8000.native.Connection('postgres', host='127.0.0.1', port=5433)
    c.run("set role authenticated")
    c.run(f"select set_config('gea.usuario', '{usuario_id}', false)")
    return c

def recusa(con, sql, **kw):
    """Executa esperando erro. Devolve a mensagem, ou None se passou."""
    try:
        con.run(sql, **kw)
        return None
    except Exception as e:
        return str(e)[:160]

a = admin()

# --- duas contas criadas, como o Supabase faria ao cadastrar ---
u1 = a.run("insert into auth.users (email) values ('mayckon@mp.arq') returning id")[0][0]
u2 = a.run("insert into auth.users (email) values ('beatriz@outro.arq') returning id")[0][0]
u3 = a.run("insert into auth.users (email) values ('caio@mp.arq') returning id")[0][0]
u4 = a.run("insert into auth.users (email) values ('intruso@fora.com') returning id")[0][0]

print("\n=== Cada um cria o seu escritório ===")
c1 = como(u1)
e1 = c1.run("select criar_empresa('Escritório de Exemplo', 'Mayckon Vares', '11222333000181', 'BRL')")[0][0]
ok("escritório 1 criado", e1 is not None)

c2 = como(u2)
e2 = c2.run("select criar_empresa('Outro Escritório', 'Beatriz Salles')")[0][0]
ok("escritório 2 criado", e2 is not None and e2 != e1)

ok("quadro já nasce com colunas",
   a.run(f"select count(*) from coluna where empresa_id = '{e1}'")[0][0] == 3)
ok("quem cria vira integrante da equipe",
   a.run(f"select count(*) from membro where empresa_id = '{e1}'")[0][0] == 1)
ok("quem cria vira administrador",
   a.run(f"select admin from perfil where id = '{u1}'")[0][0] is True)

# Até o SQL 55 uma conta não podia ter um segundo escritório e este teste conferia a recusa. Desde o 56
# (uma conta em vários escritórios) isso é PERMITIDO, de propósito, e provado em teste_multi_escritorio.py.
# Aqui a conta do escritório 1 continua com um escritório só: o resto do teste prova o isolamento básico.

print("\n=== Dados de exemplo em cada escritório ===")
c1.run("insert into contato (empresa_id, nome, documento) values (:e, 'Cliente do Mayckon', '11144477735')", e=e1)
c1.run("insert into projeto (empresa_id, nome, codigo) values (:e, 'Residência Vila Nova', 'RVN')", e=e1)
c2.run("insert into contato (empresa_id, nome, documento) values (:e, 'Cliente da Beatriz', '99988877766')", e=e2)
c2.run("insert into projeto (empresa_id, nome, codigo) values (:e, 'Galpão Industrial', 'GLI')", e=e2)

print("\n=== O teste que importa: um escritório enxerga o outro? ===")
vistos1 = [r[0] for r in c1.run("select nome from contato")]
vistos2 = [r[0] for r in c2.run("select nome from contato")]
ok("escritório 1 vê só o próprio contato", vistos1 == ['Cliente do Mayckon'], str(vistos1))
ok("escritório 2 vê só o próprio contato", vistos2 == ['Cliente da Beatriz'], str(vistos2))

proj1 = [r[0] for r in c1.run("select codigo from projeto")]
ok("escritório 1 vê só o próprio projeto", proj1 == ['RVN'], str(proj1))

emp1 = [r[0] for r in c1.run("select nome from empresa")]
ok("cada um vê só a própria empresa", emp1 == ['Escritório de Exemplo'], str(emp1))

print("\n=== Tentativas de invasão ===")
erro = recusa(c1, "update contato set nome = 'invadido' where empresa_id = :e", e=e2)
alterou = a.run(f"select nome from contato where empresa_id = '{e2}'")[0][0]
ok("não consegue alterar contato alheio", alterou == 'Cliente da Beatriz', f"ficou '{alterou}'")

c1.run("delete from contato where empresa_id = :e", e=e2)
ainda = a.run(f"select count(*) from contato where empresa_id = '{e2}'")[0][0]
ok("não consegue apagar contato alheio", ainda == 1)

erro = recusa(c1, "insert into contato (empresa_id, nome) values (:e, 'plantado')", e=e2)
ok("não consegue plantar dado dentro do escritório alheio", erro is not None, erro)

erro = recusa(c1, "update empresa set nome = 'tomada' where id = :e", e=e2)
nome2 = a.run(f"select nome from empresa where id = '{e2}'")[0][0]
ok("não consegue renomear empresa alheia", nome2 == 'Outro Escritório')

perfis = [r[0] for r in c1.run("select email from perfil")]
ok("não enxerga perfis de outro escritório", 'beatriz@outro.arq' not in perfis, str(perfis))

print("\n=== Visitante sem login ===")
anon = pg8000.native.Connection('postgres', host='127.0.0.1', port=5433)
anon.run("set role anon")
erro = recusa(anon, "select * from contato")
ok("quem não fez login não lê nada", erro is not None, erro)

print("\n=== Convite ===")
codigo = c1.run("select criar_convite('caio@mp.arq')")[0][0]
ok("código do convite é longo e aleatório", len(codigo) >= 32, f"{len(codigo)} caracteres")

c3 = como(u3)
e3 = c3.run("select aceitar_convite(:c, 'Caio Ferraz')", c=codigo)[0][0]
ok("convidado entra no escritório certo", e3 == e1)
ok("convidado não vira administrador",
   a.run(f"select admin from perfil where id = '{u3}'")[0][0] is False)
ok("convidado já enxerga os dados do escritório",
   [r[0] for r in c3.run("select nome from contato")] == ['Cliente do Mayckon'])

erro = recusa(c3, "select criar_convite('mais@um.com')")
ok("quem não é administrador não convida", erro is not None, erro)

print("\n=== Ataques ao convite ===")
codigo2 = c1.run("select criar_convite('outro@mp.arq')")[0][0]
c4 = como(u4)
erro = recusa(c4, "select aceitar_convite(:c, 'Intruso')", c=codigo2)
ok("convite não serve para e-mail diferente do convidado", erro is not None, erro)

erro = recusa(c4, "select aceitar_convite('codigo-inventado', 'Intruso')")
ok("código inventado é recusado", erro is not None, erro)

a.run(f"update convite set expira_em = now() - interval '1 day' where codigo = '{codigo2}'")
a.run(f"update auth.users set email = 'outro@mp.arq' where id = '{u4}'")
erro = recusa(c4, "select aceitar_convite(:c, 'Atrasado')", c=codigo2)
ok("convite vencido é recusado", erro is not None, erro)

a.run(f"update convite set expira_em = now() + interval '1 day' where codigo = '{codigo2}'")
c4b = como(u4)
c4b.run("select aceitar_convite(:c, 'Agora vai')", c=codigo2)
c4c = como(u4)
erro = recusa(c4c, "select aceitar_convite(:c, 'De novo')", c=codigo2)
ok("convite não pode ser usado duas vezes", erro is not None, erro)

print("\n=== Proteção ligada em todas as tabelas ===")
sem_protecao = [r[0] for r in a.run("""
    select tablename from pg_tables
     where schemaname = 'public'
       and not rowsecurity
""")]
ok("nenhuma tabela ficou sem proteção", not sem_protecao, str(sem_protecao))

sem_politica = [r[0] for r in a.run("""
    select t.tablename from pg_tables t
     where t.schemaname = 'public'
       and not exists (select 1 from pg_policies p
                        where p.schemaname = 'public' and p.tablename = t.tablename)
""")]
ok("nenhuma tabela ficou sem política", not sem_politica, str(sem_politica))

print()
print(">>> todos os casos passaram" if not falhas else f">>> {len(falhas)} FALHAS: {falhas}")
