"""
Prova, contra um PostgreSQL de verdade, de duas coisas da 1.0:

  A. O QUE O SERVIDOR RECUSA, e COM QUE CÓDIGO. O aplicativo decide "desfaço e aviso"
     ou "tento de novo mais tarde" olhando o código do erro (ErroServidor.Definitiva):
     42501, 23xxx e 22xxx desfazem; coluna ou tabela desconhecida (42703, 42P01) NÃO
     desfaz, porque é o aplicativo chegando antes do SQL. Este teste confere que o
     servidor devolve mesmo esses códigos nesses casos. Se um dia o Postgres ou um
     gatilho nosso devolver outro código, a classificação do aplicativo estaria errada
     sem ninguém perceber.

  B. O SQL 49: o administrador consegue subir a DECISÃO de um pedido de correção de
     horário pelo mesmo caminho do aplicativo (INSERT ... ON CONFLICT DO UPDATE), e
     ninguém ganha poder que não tinha. Inclui a prova de que, SEM a política do 49, a
     decisão é recusada com 42501 (o defeito original), e de que ela volta ao reaplicar.

Como rodar (precisa do PostgreSQL de teste em 127.0.0.1:5433, ver C:\\Dev\\pg-teste):

    C:\\Dev\\pg-teste\\venv\\Scripts\\python.exe -I servidor\\teste_recusa_e_decisao.py

Cria os próprios usuários e escritórios (e-mails com sufixo aleatório), então pode rodar
quantas vezes quiser no mesmo banco. NUNCA aponte para o Supabase de verdade.
"""
import re
import sys
import uuid
from pathlib import Path

import pg8000.native
import pg8000.exceptions

# Com -I o Python ignora PYTHONIOENCODING, e no Windows o padrão não tem a seta.
sys.stdout.reconfigure(encoding='utf-8')

falhas = []
def ok(caso, condicao, detalhe=""):
    print(f"  {'ok   ' if condicao else 'FALHA'} {caso}{('  -> ' + str(detalhe)) if detalhe else ''}")
    if not condicao:
        falhas.append(caso)

def conectar():
    return pg8000.native.Connection('postgres', host='127.0.0.1', port=5433)

def como(usuario_id):
    """Conexão no papel 'authenticated', como o aplicativo faria."""
    c = conectar()
    c.run("set role authenticated")
    c.run(f"select set_config('gea.usuario', '{usuario_id}', false)")
    return c

def erro(con, sql, **kw):
    """Executa esperando erro. Devolve o dicionário do erro (C = código, M = mensagem),
    ou None se passou."""
    try:
        con.run(sql, **kw)
        return None
    except pg8000.exceptions.DatabaseError as e:
        d = e.args[0]
        return d if isinstance(d, dict) else {'C': '?', 'M': str(d)}

def codigo(e):
    return e['C'] if e else None

def msg(e):
    return (e['M'][:90]) if e else ''


a = conectar()
sufixo = uuid.uuid4().hex[:8]

# ----------------------------------------------------------------- montagem
print("\n=== Montagem: dois escritórios, administrador e colega no primeiro ===")
u_adm   = a.run(f"insert into auth.users (email) values ('adm-{sufixo}@um.arq') returning id")[0][0]
u_col   = a.run(f"insert into auth.users (email) values ('col-{sufixo}@um.arq') returning id")[0][0]
u_outro = a.run(f"insert into auth.users (email) values ('adm-{sufixo}@dois.arq') returning id")[0][0]

c_adm = como(u_adm)
e1 = c_adm.run("select criar_empresa('Escritório Um', 'Admin Um')")[0][0]
cod = c_adm.run(f"select criar_convite('col-{sufixo}@um.arq')")[0][0]
c_col = como(u_col)
c_col.run("select aceitar_convite(:c, 'Colega')", c=cod)
c_outro = como(u_outro)
e2 = c_outro.run("select criar_empresa('Escritório Dois', 'Admin Dois')")[0][0]

ok("colega NÃO é administrador", a.run(f"select admin from perfil where id = '{u_col}'")[0][0] is False)
ok("o primeiro é administrador",   a.run(f"select admin from perfil where id = '{u_adm}'")[0][0] is True)

# Uma hora já fechada do colega, de três dias atrás. Quem grava é o banco (sem usuário
# logado, o gatilho deixa), como se tivesse sido lançada pelo administrador.
hora = a.run(
    "insert into registro_tempo (empresa_id, usuario_id, inicio, fim) "
    "values (:e, :u, now() - interval '3 days', now() - interval '3 days' + interval '2 hours') returning id",
    e=e1, u=u_col)[0][0]
hora_adm = a.run(
    "insert into registro_tempo (empresa_id, usuario_id, inicio, fim) "
    "values (:e, :u, now() - interval '3 days', now() - interval '3 days' + interval '1 hour') returning id",
    e=e1, u=u_adm)[0][0]

def inicio_atual(h):
    return a.run("select inicio from registro_tempo where id = :h", h=h)[0][0]
inicio_original = inicio_atual(hora)

# ====================================================================== A
print("\n=== A. Recusas do servidor e seus códigos (o que o aplicativo desfaz) ===")

# A1-A4: as frases dos gatilhos do 46/47, todas com 42501 de propósito.
e = erro(c_col, "update registro_tempo set inicio = inicio + interval '1 hour' where id = :h", h=hora)
ok("A1 colega corrigir o início da própria hora → 42501", codigo(e) == '42501', msg(e))
ok("A1b e a hora ficou como estava", inicio_atual(hora) == inicio_original)

# O caminho de verdade do aplicativo é o upsert, não o update.
# O administrador passa direto pelo gatilho do 46/47, então chega à regra do banco
# (fim depois do início). Para quem não é administrador o gatilho recusa antes (A3).
e = erro(c_adm,
         "insert into registro_tempo (id, empresa_id, usuario_id, inicio, fim) "
         "values (:h, :e, :u, now(), now() - interval '1 hour') "
         "on conflict (id) do update set inicio = excluded.inicio, fim = excluded.fim",
         h=hora_adm, e=e1, u=u_adm)
ok("A2 upsert com fim antes do início → 23514 (regra do banco)", codigo(e) == '23514', msg(e))

e = erro(c_col,
         "insert into registro_tempo (id, empresa_id, usuario_id, inicio, fim) "
         "values (:h, :e, :u, now() - interval '5 days', now() - interval '5 days' + interval '1 hour') "
         "on conflict (id) do update set inicio = excluded.inicio, fim = excluded.fim",
         h=hora, e=e1, u=u_col)
ok("A3 upsert que muda o horário de hora existente → 42501", codigo(e) == '42501', msg(e))
ok("A3b a hora continua com o horário original", inicio_atual(hora) == inicio_original)

e = erro(c_col,
         "insert into registro_tempo (empresa_id, usuario_id, inicio, fim) "
         "values (:e, :u, now() - interval '3 days', now() - interval '3 days' + interval '1 hour')",
         e=e1, u=u_adm)
ok("A4 lançar hora em nome de outra pessoa → 42501", codigo(e) == '42501', msg(e))

e = erro(c_col,
         "insert into registro_tempo (empresa_id, usuario_id, inicio, fim) "
         "values (:e, :u, now() - interval '10 days', now() - interval '10 days' + interval '1 hour')",
         e=e1, u=u_col)
ok("A5 hora manual antiga (só administrador lança) → 42501", codigo(e) == '42501', msg(e))

e = erro(c_col, "update registro_tempo set usuario_id = :o where id = :h", o=u_adm, h=hora)
ok("A6 passar a hora para outra pessoa → 42501", codigo(e) == '42501', msg(e))

# A7-A10: 23xxx e 22xxx, "regra do banco" e "dado que não cabe".
e = erro(c_col,
         "insert into registro_tempo (empresa_id, usuario_id, tarefa_id, inicio) values (:e, :u, :t, now())",
         e=e1, u=u_col, t=str(uuid.uuid4()))
ok("A7 tarefa que não existe → 23503 (chave estrangeira)", codigo(e) == '23503', msg(e))

e = erro(c_col, "insert into contato (empresa_id, nome) values (:e, null)", e=e1)
ok("A8 campo obrigatório vazio → 23502", codigo(e) == '23502', msg(e))

e = erro(c_col, "insert into registro_tempo (empresa_id, usuario_id, inicio) values (:e, :u, 'não é data')",
         e=e1, u=u_col)
ok("A9 valor que não cabe no tipo → 22xxx", (codigo(e) or '').startswith('22'), f"{codigo(e)} {msg(e)}")

id_fixo = str(uuid.uuid4())
c_adm.run("insert into contato (id, empresa_id, nome) values (:i, :e, 'Repetido')", i=id_fixo, e=e1)
e = erro(c_adm, "insert into contato (id, empresa_id, nome) values (:i, :e, 'Repetido')", i=id_fixo, e=e1)
ok("A10 chave repetida → 23505", codigo(e) == '23505', msg(e))

# A11-A12: o que NÃO pode desfazer. É o aplicativo chegando antes do SQL.
e = erro(c_col, "update registro_tempo set coluna_que_nao_existe = 1 where id = :h", h=hora)
ok("A11 coluna desconhecida → 42703 (NÃO está na lista de desfazer)", codigo(e) == '42703', msg(e))

e = erro(c_col, "select * from tabela_que_nao_existe")
ok("A12 tabela desconhecida → 42P01 (NÃO está na lista de desfazer)", codigo(e) == '42P01', msg(e))

# A13: a lista do aplicativo, escrita aqui para o teste falhar se alguém a mudar sem pensar.
def definitiva(c):  # espelho de ErroServidor.Definitiva
    return c == '42501' or c.startswith('23') or c.startswith('22')
ok("A13 42703 e 42P01 ficam de fora da lista de desfazer", not definitiva('42703') and not definitiva('42P01'))

# ====================================================================== B
print("\n=== B. SQL 49: decisão do administrador sobre o pedido de correção ===")

def pedido_sql():
    return ("insert into solicitacao_tempo (id, empresa_id, registro_id, solicitante_id, inicio_anterior, "
            "fim_anterior, novo_inicio, novo_fim, motivo, situacao, decidido_por, decidido_em) "
            "values (:id, :e, :r, :s, :ia, :fa, :ni, :nf, :m, :sit, :dp, :de)")

def upsert_sql():
    return pedido_sql() + (" on conflict (id) do update set novo_inicio = excluded.novo_inicio, "
                           "novo_fim = excluded.novo_fim, motivo = excluded.motivo, "
                           "situacao = excluded.situacao, decidido_por = excluded.decidido_por, "
                           "decidido_em = excluded.decidido_em")

def linha_original(h):
    return a.run("select inicio, fim from registro_tempo where id = :h", h=h)[0]

ini, fim = linha_original(hora)

def parametros(id_, registro, solicitante, situacao='pendente', decidido_por=None, decidido_em=None,
               empresa=None):
    return dict(id=id_, e=empresa or e1, r=registro, s=solicitante, ia=ini, fa=fim,
                ni=ini, nf=fim, m='preciso corrigir', sit=situacao, dp=decidido_por, de=decidido_em)

# B1: o colega pede a correção de uma hora sua.
ped = str(uuid.uuid4())
e = erro(c_col, pedido_sql(), **parametros(ped, hora, u_col))
ok("B1 colega pede correção da própria hora", e is None, msg(e))

# B2-B4: pedidos que não valem.
e = erro(c_col, pedido_sql(), **parametros(str(uuid.uuid4()), hora_adm, u_col))
ok("B2 colega não pede correção de hora que não é dele → 42501", codigo(e) == '42501', msg(e))

e = erro(c_col, pedido_sql(), **parametros(str(uuid.uuid4()), hora, u_adm))
ok("B3 colega não pede em nome de outra pessoa → 42501", codigo(e) == '42501', msg(e))

e = erro(c_col, pedido_sql(), **parametros(str(uuid.uuid4()), hora, u_col, situacao='aprovada', decidido_por=u_col))
ok("B4 colega não cria o pedido já aprovado → 42501", codigo(e) == '42501', msg(e))

# B5-B6: o colega não decide o próprio pedido, nem por update nem por upsert.
e = erro(c_col, "update solicitacao_tempo set situacao = 'aprovada', decidido_por = :u where id = :i", u=u_col, i=ped)
situacao = a.run("select situacao from solicitacao_tempo where id = :i", i=ped)[0][0]
ok("B5 colega não aprova o próprio pedido (update)", situacao == 'pendente', f"{codigo(e)} {msg(e)} / situação={situacao}")

e = erro(c_col, upsert_sql(), **parametros(ped, hora, u_col, 'aprovada', u_col, '2026-01-01 00:00:00+00'))
situacao = a.run("select situacao from solicitacao_tempo where id = :i", i=ped)[0][0]
ok("B6 colega não aprova o próprio pedido (upsert) → 42501", codigo(e) == '42501' and situacao == 'pendente',
   f"{codigo(e)} / situação={situacao}")

# B7: o caminho do administrador, exatamente como o aplicativo sobe.
e = erro(c_adm, upsert_sql(), **parametros(ped, hora, u_col, 'aprovada', u_adm, '2026-01-01 00:00:00+00'))
sit, por = a.run("select situacao, decidido_por from solicitacao_tempo where id = :i", i=ped)[0]
ok("B7 administrador sobe a decisão pelo upsert do aplicativo", e is None and sit == 'aprovada' and str(por) == str(u_adm),
   f"{codigo(e)} {msg(e)} / situação={sit}")

# B8: depois de decidido, o colega não mexe mais.
e = erro(c_col, "update solicitacao_tempo set motivo = 'mudei de ideia' where id = :i", i=ped)
motivo = a.run("select motivo from solicitacao_tempo where id = :i", i=ped)[0][0]
ok("B8 colega não altera pedido já decidido", motivo == 'preciso corrigir', f"motivo='{motivo}'")

# B9: administrador de OUTRO escritório não decide pedido alheio.
ped2 = str(uuid.uuid4())
c_col.run(pedido_sql(), **parametros(ped2, hora, u_col))
e = erro(c_outro, "update solicitacao_tempo set situacao = 'aprovada', decidido_por = :u where id = :i", u=u_outro, i=ped2)
sit2 = a.run("select situacao from solicitacao_tempo where id = :i", i=ped2)[0][0]
ok("B9 administrador de outro escritório não decide (update)", sit2 == 'pendente', f"{codigo(e)} / situação={sit2}")

e = erro(c_outro, upsert_sql(), **parametros(ped2, hora, u_col, 'aprovada', u_outro, '2026-01-01 00:00:00+00'))
sit2 = a.run("select situacao from solicitacao_tempo where id = :i", i=ped2)[0][0]
ok("B10 administrador de outro escritório não decide (upsert) → 42501", codigo(e) == '42501' and sit2 == 'pendente',
   f"{codigo(e)} / situação={sit2}")

# B11: nem o administrador do outro escritório cria pedido dentro do escritório 1.
e = erro(c_outro, pedido_sql(), **parametros(str(uuid.uuid4()), hora, u_col, 'aprovada', u_outro))
ok("B11 administrador de fora não planta pedido no escritório alheio → 42501", codigo(e) == '42501', msg(e))

# B12-B14: quem enxerga o quê.
vistos_col   = {str(r[0]) for r in c_col.run("select id from solicitacao_tempo")}
vistos_adm   = {str(r[0]) for r in c_adm.run("select id from solicitacao_tempo")}
vistos_outro = {str(r[0]) for r in c_outro.run("select id from solicitacao_tempo")}
ok("B12 o colega vê os próprios pedidos", {ped, ped2} <= vistos_col)
ok("B13 o administrador vê os do escritório", {ped, ped2} <= vistos_adm)
ok("B14 o outro escritório não vê nenhum", vistos_outro == set(), str(vistos_outro))

# B15: apagar de verdade ninguém apaga pelo aplicativo.
e = erro(c_adm, "delete from solicitacao_tempo where id = :i", i=ped)
existe = a.run("select count(*) from solicitacao_tempo where id = :i", i=ped)[0][0]
ok("B15 nem o administrador apaga o histórico → 42501", codigo(e) == '42501' and existe == 1, f"{codigo(e)}")

# B16: aprovar e aplicar o novo horário. O administrador pode mexer na hora (46).
e = erro(c_adm, "update registro_tempo set inicio = inicio - interval '1 hour' where id = :h", h=hora)
ok("B16 o administrador corrige o horário da hora", e is None, msg(e))

# B17: a tabela nova está no sincronismo.
tabelas = {r[0] for r in c_adm.run("select tabela from tabelas_com_mudanca(now() - interval '1 day')")}
ok("B17 solicitacao_tempo está em tabelas_com_mudanca", 'solicitacao_tempo' in tabelas)

# ------------------------------------------------- B18: o defeito original, de propósito
print("\n=== B18. Sem a política do 49, a decisão é recusada (o defeito que o 49 corrige) ===")
arquivo_49 = Path(__file__).with_name('49_solicitacao_tempo_decisao_do_admin.sql')
comandos_49 = [c.strip() for c in re.sub(r'--[^\n]*', '', arquivo_49.read_text(encoding='utf-8')).split(';') if c.strip()]

a.run("drop policy if exists solicitacao_tempo_decidir_upsert on solicitacao_tempo")
try:
    ped3 = str(uuid.uuid4())
    c_col.run(pedido_sql(), **parametros(ped3, hora, u_col))
    e = erro(c_adm, upsert_sql(), **parametros(ped3, hora, u_col, 'aprovada', u_adm, '2026-01-01 00:00:00+00'))
    sit3 = a.run("select situacao from solicitacao_tempo where id = :i", i=ped3)[0][0]
    ok("B18 sem o 49, o upsert da decisão volta 42501 (o defeito)", codigo(e) == '42501' and sit3 == 'pendente',
       f"{codigo(e)} / situação={sit3}")
finally:
    for c in comandos_49:      # reaplica o arquivo de verdade, não uma cópia
        a.run(c)

e = erro(c_adm, upsert_sql(), **parametros(ped3, hora, u_col, 'aprovada', u_adm, '2026-01-01 00:00:00+00'))
sit3 = a.run("select situacao from solicitacao_tempo where id = :i", i=ped3)[0][0]
ok("B19 com o 49 reaplicado, a mesma decisão passa", e is None and sit3 == 'aprovada', f"{codigo(e)} / situação={sit3}")

# ====================================================================== C
print("\n=== C. SQL 50: remover administrador ===")
def eh_admin(u):
    return a.run("select admin from perfil where id = :u", u=u)[0][0]

c_adm.run("select tornar_administrador(:u)", u=u_col)
ok("C0 colega promovido (ponto de partida)", eh_admin(u_col) is True)

e = erro(c_outro, "select remover_administrador(:u)", u=u_col)
ok("C1 administrador de OUTRO escritório não remove ninguém daqui", e is not None and eh_admin(u_col) is True,
   f"{codigo(e)} {msg(e)}")

e = erro(c_adm, "select remover_administrador(:u)", u=u_adm)
ok("C2 ninguém remove a si mesmo → 42501", codigo(e) == '42501' and eh_admin(u_adm) is True, msg(e))

# O colega, ainda administrador, também não pode se remover (mesma regra).
c_col2 = como(u_col)
e = erro(c_col2, "select remover_administrador(:u)", u=u_col)
ok("C3 o colega administrador também não remove a si mesmo", codigo(e) == '42501' and eh_admin(u_col) is True, msg(e))

e = erro(c_adm, "select remover_administrador(:u)", u=u_col)
ok("C4 administrador remove outro administrador do escritório", e is None and eh_admin(u_col) is False, msg(e))

e = erro(c_adm, "select remover_administrador(:u)", u=u_col)
ok("C5 repetir o pedido não dá erro (a fila do aplicativo pode repetir)", e is None and eh_admin(u_col) is False, msg(e))

c_col3 = como(u_col)
e = erro(c_col3, "select tornar_administrador(:u)", u=u_col)
ok("C6 quem foi removido não se promove de volta", e is not None and eh_admin(u_col) is False, msg(e))

e = erro(c_col3, "select remover_administrador(:u)", u=u_adm)
ok("C7 quem foi removido não remove o outro → 42501", codigo(e) == '42501' and eh_admin(u_adm) is True, msg(e))

e = erro(c_col3, "update perfil set admin = true where id = :u", u=u_col)
ok("C8 a coluna admin continua travada para gravação direta", eh_admin(u_col) is False, f"{codigo(e)} {msg(e)}")

anon = conectar()
anon.run("set role anon")
e = erro(anon, "select remover_administrador(:u)", u=u_col)
ok("C9 quem não fez login não executa a função → 42501", codigo(e) == '42501', msg(e))

e = erro(c_adm, "select remover_administrador(:u)", u=str(uuid.uuid4()))
ok("C10 id que não existe → erro claro, nada muda", e is not None and 'não encontrada' in e['M'], msg(e))

c_adm.run("select tornar_administrador(:u)", u=u_col)
ok("C11 dá para promover de novo depois", eh_admin(u_col) is True)

# ====================================================================== D
print("\n=== D. SQL 51: tutorial já visto (cada pessoa só mexe nos próprios) ===")
def upsert_visto(con, usuario, tela, versao):
    return erro(con,
        "insert into tutorial_visto (usuario_id, tela, versao) values (:u, :t, :v) "
        "on conflict (usuario_id, tela) do update set versao = excluded.versao, visto_em = now()",
        u=usuario, t=tela, v=versao)

e = upsert_visto(c_col, u_col, 'projetos', 1)
ok("D1 a pessoa marca a própria tela como vista", e is None, msg(e))
e = upsert_visto(c_col, u_col, 'projetos', 2)
versao = a.run("select versao from tutorial_visto where usuario_id = :u and tela = 'projetos'", u=u_col)[0][0]
ok("D2 repetir sobe a versão (upsert), sem duplicar",
   e is None and versao == 2 and a.run("select count(*) from tutorial_visto where usuario_id = :u", u=u_col)[0][0] == 1)

e = upsert_visto(c_col, u_adm, 'projetos', 1)
ok("D3 não marca em nome de outra pessoa → 42501", codigo(e) == '42501', msg(e))
e = upsert_visto(c_adm, u_col, 'projetos', 9)
versao = a.run("select versao from tutorial_visto where usuario_id = :u and tela = 'projetos'", u=u_col)[0][0]
ok("D4 nem o administrador mexe no que o colega viu", codigo(e) == '42501' and versao == 2, f"{codigo(e)} / versão={versao}")

upsert_visto(c_adm, u_adm, 'tempo', 1)
vistas_col = {r[0] for r in c_col.run("select tela from tutorial_visto")}
vistas_adm = {r[0] for r in c_adm.run("select tela from tutorial_visto")}
ok("D5 cada um lê só as próprias", vistas_col == {'projetos'} and vistas_adm == {'tempo'}, f"{vistas_col} / {vistas_adm}")

e = erro(c_col, "delete from tutorial_visto where usuario_id = :u", u=u_col)
ok("D6 ninguém apaga pelo aplicativo → 42501", codigo(e) == '42501', msg(e))

e = erro(c_col, "insert into tutorial_visto (usuario_id, tela, versao) values (:u, '', 1)", u=u_col)
ok("D7 nome de tela vazio → 23514", codigo(e) == '23514', msg(e))
e = erro(c_col, "insert into tutorial_visto (usuario_id, tela, versao) values (:u, 'x', 0)", u=u_col)
ok("D8 versão zero → 23514", codigo(e) == '23514', msg(e))

e = erro(anon, "select * from tutorial_visto")
ok("D9 quem não fez login não lê → 42501", codigo(e) == '42501', msg(e))

# ====================================================================== E
print("\n=== E. SQL 52: reuniões e propostas por projeto ===")
proj1 = a.run("insert into projeto (empresa_id, nome, codigo) values (:e, 'Projeto E1', 'PE1') returning id", e=e1)[0][0]
proj2 = a.run("insert into projeto (empresa_id, nome, codigo) values (:e, 'Projeto E2', 'PE2') returning id", e=e2)[0][0]
c_col_e = como(u_col)   # colega comum (já foi promovido e removido acima; aqui só importa que NÃO é administrador)
c_col_e.run("select 1")

def reuniao(con, empresa, projeto, tipo='video', resumo='decidimos X'):
    return erro(con,
        "insert into reuniao (empresa_id, projeto_id, tipo, resumo) values (:e, :p, :t, :r)",
        e=empresa, p=projeto, t=tipo, r=resumo)

e = reuniao(c_col_e, e1, proj1)
ok("E1 qualquer integrante registra reunião no próprio escritório", e is None, msg(e))
e = reuniao(c_col_e, e1, proj1, tipo='presencial')
ok("E1b e de outro tipo", e is None, msg(e))

e = reuniao(c_col_e, e1, proj1, tipo='whatsapp')
ok("E2 tipo inválido → 23514", codigo(e) == '23514', msg(e))
e = reuniao(c_col_e, e1, str(uuid.uuid4()))
ok("E3 projeto que não existe → 42501 (a regra de acesso barra antes da chave estrangeira: não revela se o projeto existe)",
   codigo(e) == '42501', msg(e))

e = reuniao(c_outro, e2, proj1)
ok("E4 outro escritório não registra reunião em projeto alheio (empresa errada) → 42501 ou 23503",
   codigo(e) in ('42501', '23503') and a.run("select count(*) from reuniao where projeto_id = :p", p=proj1)[0][0] == 2, f"{codigo(e)} {msg(e)}")
e = reuniao(c_outro, e1, proj1)
ok("E4b nem dizendo que é do escritório 1 → 42501", codigo(e) == '42501', msg(e))

vistas_outro = c_outro.run("select count(*) from reuniao")[0][0]
vistas_col = c_col_e.run("select count(*) from reuniao")[0][0]
ok("E5 cada escritório vê só as próprias reuniões", vistas_outro == 0 and vistas_col == 2, f"{vistas_outro} / {vistas_col}")

c_outro.run("delete from reuniao where projeto_id = :p", p=proj1)
ok("E6 outro escritório não apaga reunião alheia", a.run("select count(*) from reuniao where projeto_id = :p", p=proj1)[0][0] == 2)

def propostas(con, empresa, projeto, enviadas, contratadas):
    return erro(con,
        "insert into acompanhamento_projeto (id, empresa_id, propostas_enviadas, propostas_contratadas) "
        "values (:p, :e, :a, :c) on conflict (id) do update set "
        "propostas_enviadas = excluded.propostas_enviadas, propostas_contratadas = excluded.propostas_contratadas",
        p=projeto, e=empresa, a=enviadas, c=contratadas)

e = propostas(c_col_e, e1, proj1, 3, 4)
ok("E7 registra propostas enviadas e contratadas", e is None, msg(e))
e = propostas(c_col_e, e1, proj1, 8, 4)
linha = a.run("select propostas_enviadas, propostas_contratadas from acompanhamento_projeto where id = :p", p=proj1)
ok("E8 repetir é upsert (uma linha só por projeto), e passar do limite é permitido (o app avisa)",
   e is None and linha == [[8, 4]] and a.run("select count(*) from acompanhamento_projeto where id = :p", p=proj1)[0][0] == 1, str(linha))
e = propostas(c_col_e, e1, proj1, -1, 4)
ok("E9 contagem negativa → 23514", codigo(e) == '23514', msg(e))
e = propostas(c_outro, e2, proj1, 1, 1)
ok("E10 outro escritório não cria acompanhamento de projeto alheio", e is not None, f"{codigo(e)} {msg(e)}")
e = propostas(c_outro, e1, proj1, 99, 99)
linha = a.run("select propostas_enviadas from acompanhamento_projeto where id = :p", p=proj1)[0][0]
ok("E10b nem fingindo ser do escritório 1 (upsert não altera a linha) → 42501", codigo(e) == '42501' and linha == 8, f"{codigo(e)} / enviadas={linha}")

e = erro(anon, "select * from reuniao")
ok("E11 quem não fez login não lê reunião → 42501", codigo(e) == '42501', msg(e))
e = erro(anon, "select * from acompanhamento_projeto")
ok("E11b nem o acompanhamento → 42501", codigo(e) == '42501', msg(e))

tabelas = {r[0] for r in c_col_e.run("select tabela from tabelas_com_mudanca(now() - interval '1 day')")}
ok("E12 as duas tabelas estão em tabelas_com_mudanca", {'reuniao', 'acompanhamento_projeto'} <= tabelas)
ok("E12b e a função continua com as anteriores", {'solicitacao_tempo', 'sugestao', 'removido'} <= tabelas)

a.run("delete from projeto where id = :p", p=proj1)
ok("E13 apagar o projeto leva as reuniões e o acompanhamento junto",
   a.run("select count(*) from reuniao where projeto_id = :p", p=proj1)[0][0] == 0
   and a.run("select count(*) from acompanhamento_projeto where id = :p", p=proj1)[0][0] == 0)

# ====================================================================== F
print("\n=== F. SQL 53: fases (grupos de templates) e fases contratadas ===")
proj_f1 = a.run("insert into projeto (empresa_id, nome, codigo) values (:e, 'Projeto F1', 'PF1') returning id", e=e1)[0][0]
proj_f2 = a.run("insert into projeto (empresa_id, nome, codigo) values (:e, 'Projeto F2', 'PF2') returning id", e=e2)[0][0]
c_f = como(u_col)   # colega comum

g1 = c_f.run("insert into modelo_grupo (empresa_id, nome, ordem) values (:e, 'Fase 1 — Estudo', 0) returning id", e=e1)[0][0]
g1b = c_f.run("insert into modelo_grupo (empresa_id, nome, ordem) values (:e, 'Fase 2 — Executivo', 1) returning id", e=e1)[0][0]
g2 = c_outro.run("insert into modelo_grupo (empresa_id, nome, ordem) values (:e, 'Fase do outro', 0) returning id", e=e2)[0][0]
ok("F1 qualquer integrante cria fases no próprio escritório", g1 is not None and g1b is not None)

e = erro(c_f, "insert into modelo_grupo (empresa_id, nome) values (:e, '   ')", e=e1)
ok("F2 nome de fase em branco → 23514", codigo(e) == '23514', msg(e))
e = erro(c_f, "insert into modelo_grupo (empresa_id, nome) values (:e, 'Invasora')", e=e2)
ok("F3 não cria fase dentro do escritório alheio → 42501", codigo(e) == '42501', msg(e))
ok("F4 cada escritório vê só as próprias fases",
   [r[0] for r in c_f.run("select nome from modelo_grupo order by ordem")] == ['Fase 1 — Estudo', 'Fase 2 — Executivo']
   and [r[0] for r in c_outro.run("select nome from modelo_grupo")] == ['Fase do outro'])

# template em uma fase
m1 = c_f.run("insert into modelo (empresa_id, nome) values (:e, 'Template A') returning id", e=e1)[0][0]
e = erro(c_f, "update modelo set grupo_id = :g where id = :m", g=g1, m=m1)
ok("F5 coloca o template numa fase do próprio escritório", e is None and a.run("select grupo_id from modelo where id = :m", m=m1)[0][0] == g1, msg(e))
e = erro(c_f, "update modelo set grupo_id = :g where id = :m", g=g2, m=m1)
ok("F6 NÃO põe o template numa fase de OUTRO escritório → 42501",
   codigo(e) == '42501' and a.run("select grupo_id from modelo where id = :m", m=m1)[0][0] == g1, f"{codigo(e)} {msg(e)}")
e = erro(c_f, "insert into modelo (empresa_id, nome, grupo_id) values (:e, 'Sem fase', null)", e=e1)
ok("F6b template sem fase continua valendo (a política antiga não quebrou)", e is None, msg(e))

# fases contratadas por projeto
def contratar(con, empresa, projeto, grupo):
    return erro(con, "insert into projeto_fase (empresa_id, projeto_id, grupo_id) values (:e, :p, :g)",
                e=empresa, p=projeto, g=grupo)

e = contratar(c_f, e1, proj_f1, g1)
ok("F7 contrata a Fase 1 no projeto", e is None, msg(e))
e = contratar(c_f, e1, proj_f1, g1)
ok("F7b contratar a mesma fase de novo → 23505 (uma linha por projeto e fase)", codigo(e) == '23505', msg(e))
e = contratar(c_f, e1, proj_f1, g2)
ok("F8 não contrata fase de OUTRO escritório → 42501", codigo(e) == '42501', msg(e))
e = contratar(c_outro, e2, proj_f1, g2)
ok("F9 outro escritório não contrata fase em projeto alheio → 42501", codigo(e) == '42501', msg(e))
e = contratar(c_outro, e1, proj_f1, g2)
ok("F9b nem fingindo ser do escritório 1 → 42501", codigo(e) == '42501', msg(e))
ok("F10 cada escritório vê só as próprias fases contratadas",
   c_f.run("select count(*) from projeto_fase")[0][0] == 1 and c_outro.run("select count(*) from projeto_fase")[0][0] == 0)

e = erro(anon, "select * from modelo_grupo")
ok("F11 quem não fez login não lê fases → 42501", codigo(e) == '42501', msg(e))

tabelas = {r[0] for r in c_f.run("select tabela from tabelas_com_mudanca(now() - interval '1 day')")}
ok("F12 as duas tabelas entram em tabelas_com_mudanca e as anteriores seguem",
   {'modelo_grupo', 'projeto_fase', 'reuniao', 'solicitacao_tempo', 'removido'} <= tabelas)

# apagar a fase: o template fica sem fase, a contratação some, nada mais é apagado
contratar(c_f, e1, proj_f1, g1b)
c_f.run("delete from modelo_grupo where id = :g", g=g1)
ok("F13 apagar a fase NÃO apaga o template: ele fica sem fase",
   a.run("select count(*) from modelo where id = :m", m=m1)[0][0] == 1
   and a.run("select grupo_id from modelo where id = :m", m=m1)[0][0] is None)
ok("F13b e a contratação daquela fase some, a de outra fica",
   a.run("select count(*) from projeto_fase where grupo_id = :g", g=g1)[0][0] == 0
   and a.run("select count(*) from projeto_fase where grupo_id = :g", g=g1b)[0][0] == 1)

a.run("delete from projeto where id = :p", p=proj_f1)
ok("F14 apagar o projeto leva as fases contratadas dele junto",
   a.run("select count(*) from projeto_fase where projeto_id = :p", p=proj_f1)[0][0] == 0)

print()
if falhas:
    print(f">>> {len(falhas)} CASO(S) FALHARAM:")
    for f in falhas:
        print("   -", f)
    sys.exit(1)
print(">>> todos os casos passaram")
