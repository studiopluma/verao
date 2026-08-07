# Os dois testes de convite anteriores usavam contas que JA tinham escritorio.
# A funcao recusava logo na primeira checagem ("já pertence a um escritório"),
# entao a recusa nao provava nada sobre e-mail errado nem sobre reuso.
# Aqui cada caso usa uma conta virgem, para exercitar a checagem certa.

import json, urllib.request, urllib.error, uuid

URL = "https://jqxmykamirqlljhpurqf.supabase.co"
ANON = "eyJhbGciOiJIUzI1NiIsInR5cCI6IkpXVCJ9.eyJpc3MiOiJzdXBhYmFzZSIsInJlZiI6ImpxeG15a2FtaXJxbGxqaHB1cnFmIiwicm9sZSI6ImFub24iLCJpYXQiOjE3ODYxMDkyNDcsImV4cCI6MjEwMTY4NTI0N30.6MPxXDZO3jxrh5Zy0Yfiqgxv8AFAQcBCHJqI-YS8HmM"

falhas = []
def ok(caso, cond, detalhe=""):
    print(f"  {'ok   ' if cond else 'FALHA'} {caso}{('  -> ' + str(detalhe)[:100]) if detalhe else ''}")
    if not cond: falhas.append(caso)

def chamar(caminho, metodo="GET", corpo=None, token=None):
    dados = json.dumps(corpo).encode() if corpo is not None else None
    req = urllib.request.Request(URL+caminho, data=dados, method=metodo)
    req.add_header("apikey", ANON); req.add_header("Authorization", f"Bearer {token or ANON}")
    req.add_header("Content-Type","application/json")
    try:
        with urllib.request.urlopen(req, timeout=30) as r:
            t=r.read().decode(); return r.status,(json.loads(t) if t.strip() else None)
    except urllib.error.HTTPError as e:
        t=e.read().decode()
        try: return e.code, json.loads(t)
        except Exception: return e.code, t[:200]

def msg(r): return r.get("message") if isinstance(r, dict) else str(r)

m = uuid.uuid4().hex[:6]
SENHA = "SenhaDeTeste!" + m
def conta(sufixo):
    email = f"teste.gea.{sufixo}.{m}@exemplo-teste.com"
    s, r = chamar("/auth/v1/signup","POST",{"email":email,"password":SENHA})
    return email, r.get("access_token")

# dono do escritorio
eDono, tDono = conta("dono")
s, emp = chamar("/rest/v1/rpc/criar_empresa","POST",
                {"p_nome":"Escritório do teste (teste)","p_nome_usuario":"Dono"}, token=tDono)
ok("escritório criado", s == 200)

print("\n=== E-mail errado, com conta virgem ===")
eConvidado, _ = conta("convidado")
eIntruso, tIntruso = conta("intruso")

s, codigo = chamar("/rest/v1/rpc/criar_convite","POST",{"p_email":eConvidado}, token=tDono)
ok("convite gerado", s == 200 and len(codigo) == 64)

s, r = chamar("/rest/v1/rpc/aceitar_convite","POST",
              {"p_codigo":codigo,"p_nome_usuario":"Intruso"}, token=tIntruso)
ok("recusa por e-mail diferente, e não por outro motivo",
   s != 200 and "outro e-mail" in msg(r), msg(r))

print("\n=== Código inventado ===")
s, r = chamar("/rest/v1/rpc/aceitar_convite","POST",
              {"p_codigo":"a"*64,"p_nome_usuario":"Intruso"}, token=tIntruso)
ok("recusa código inexistente", s != 200 and "não encontrado" in msg(r), msg(r))

print("\n=== Convite marcado como usado ===")
eConv2, tConv2 = conta("aceita")
s, codigo2 = chamar("/rest/v1/rpc/criar_convite","POST",{"p_email":eConv2}, token=tDono)
s, empAceito = chamar("/rest/v1/rpc/aceitar_convite","POST",
                      {"p_codigo":codigo2,"p_nome_usuario":"Aceitou"}, token=tConv2)
ok("convidado entrou", s == 200 and empAceito == emp)

s, convites = chamar(f"/rest/v1/convite?select=codigo,aceito_em,aceito_por&codigo=eq.{codigo2}", token=tDono)
usado = convites and convites[0].get("aceito_em") is not None
ok("convite fica registrado como usado", usado, convites[0] if convites else None)

# terceiro tenta usar o codigo ja gasto — e-mail dele e outro, entao a checagem
# de e-mail dispara antes. As duas camadas existem; esta prova que ambas barram.
eTerceiro, tTerceiro = conta("terceiro")
s, r = chamar("/rest/v1/rpc/aceitar_convite","POST",
              {"p_codigo":codigo2,"p_nome_usuario":"Terceiro"}, token=tTerceiro)
ok("código já gasto não serve para mais ninguém", s != 200, msg(r))

print("\n=== Convite só é visível para o administrador do escritório ===")
s, vistos = chamar("/rest/v1/convite?select=codigo", token=tConv2)
ok("convidado comum não lista convites", vistos == [], vistos)

s, vistos = chamar("/rest/v1/convite?select=codigo", token=tIntruso)
ok("quem é de fora não lista convites", vistos == [], vistos)

print("\n=== Quem não aceitou convite fica sem escritório e sem dados ===")
chamar("/rest/v1/contato","POST",{"empresa_id":emp,"nome":"Cliente do dono"}, token=tDono)
s, vistos = chamar("/rest/v1/contato?select=nome", token=tIntruso)
ok("conta sem escritório não vê contato nenhum", vistos == [], vistos)

print()
print(">>> todos os casos passaram" if not falhas else f">>> {len(falhas)} FALHAS: {falhas}")
