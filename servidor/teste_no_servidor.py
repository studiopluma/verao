import json, urllib.request, urllib.error, uuid

URL = "https://jqxmykamirqlljhpurqf.supabase.co"
ANON = "eyJhbGciOiJIUzI1NiIsInR5cCI6IkpXVCJ9.eyJpc3MiOiJzdXBhYmFzZSIsInJlZiI6ImpxeG15a2FtaXJxbGxqaHB1cnFmIiwicm9sZSI6ImFub24iLCJpYXQiOjE3ODYxMDkyNDcsImV4cCI6MjEwMTY4NTI0N30.6MPxXDZO3jxrh5Zy0Yfiqgxv8AFAQcBCHJqI-YS8HmM"

falhas = []
def ok(caso, cond, detalhe=""):
    print(f"  {'ok   ' if cond else 'FALHA'} {caso}{('  -> ' + str(detalhe)[:110]) if detalhe else ''}")
    if not cond: falhas.append(caso)

def chamar(caminho, metodo="GET", corpo=None, token=None, extra=None):
    dados = json.dumps(corpo).encode() if corpo is not None else None
    req = urllib.request.Request(URL + caminho, data=dados, method=metodo)
    req.add_header("apikey", ANON)
    req.add_header("Authorization", f"Bearer {token or ANON}")
    req.add_header("Content-Type", "application/json")
    for k, v in (extra or {}).items():
        req.add_header(k, v)
    try:
        with urllib.request.urlopen(req, timeout=30) as r:
            t = r.read().decode()
            return r.status, (json.loads(t) if t.strip() else None)
    except urllib.error.HTTPError as e:
        t = e.read().decode()
        try: return e.code, json.loads(t)
        except Exception: return e.code, t

def cadastrar(email, senha):
    s, r = chamar("/auth/v1/signup", "POST", {"email": email, "password": senha})
    return r.get("access_token") if isinstance(r, dict) else None, r

marca = uuid.uuid4().hex[:6]
e1 = f"teste.gea.a.{marca}@exemplo-teste.com"
e2 = f"teste.gea.b.{marca}@exemplo-teste.com"
e3 = f"teste.gea.c.{marca}@exemplo-teste.com"
SENHA = "SenhaDeTeste!" + marca

print("=== Cadastro de contas ===")
t1, r1 = cadastrar(e1, SENHA)
ok("conta A cadastrada e já autenticada", t1 is not None, r1 if not t1 else "")
t2, _ = cadastrar(e2, SENHA)
ok("conta B cadastrada", t2 is not None)
t3, _ = cadastrar(e3, SENHA)
ok("conta C cadastrada", t3 is not None)

if not (t1 and t2 and t3):
    print("\n>>> não dá para seguir sem as contas"); raise SystemExit(1)

print("\n=== Cada conta cria o seu escritório ===")
s, emp1 = chamar("/rest/v1/rpc/criar_empresa", "POST",
                 {"p_nome": "Escritório de Exemplo (teste)", "p_nome_usuario": "Mayckon Teste",
                  "p_cnpj": "11222333000181", "p_moeda": "BRL"}, token=t1)
ok("escritório A criado", s == 200, emp1)

s, emp2 = chamar("/rest/v1/rpc/criar_empresa", "POST",
                 {"p_nome": "Escritório Rival (teste)", "p_nome_usuario": "Beatriz Teste"}, token=t2)
ok("escritório B criado", s == 200 and emp2 != emp1)

s, r = chamar("/rest/v1/rpc/criar_empresa", "POST",
              {"p_nome": "Segunda tentativa", "p_nome_usuario": "X"}, token=t1)
ok("recusa criar segundo escritório na mesma conta", s != 200, r.get("message") if isinstance(r, dict) else r)

print("\n=== Dados em cada escritório ===")
chamar("/rest/v1/contato", "POST",
       {"empresa_id": emp1, "nome": "Cliente do A", "documento": "11144477735"}, token=t1)
chamar("/rest/v1/contato", "POST",
       {"empresa_id": emp2, "nome": "Cliente do B"}, token=t2)

s, vistos1 = chamar("/rest/v1/contato?select=nome", token=t1)
s, vistos2 = chamar("/rest/v1/contato?select=nome", token=t2)
ok("A vê só o próprio contato", [c["nome"] for c in vistos1] == ["Cliente do A"], vistos1)
ok("B vê só o próprio contato", [c["nome"] for c in vistos2] == ["Cliente do B"], vistos2)

print("\n=== Tentativas de invasão, pela API real ===")
s, r = chamar("/rest/v1/contato", "POST",
              {"empresa_id": emp2, "nome": "plantado por A"}, token=t1)
ok("A não planta dado no escritório de B", s != 201, r.get("message") if isinstance(r, dict) else s)

s, r = chamar(f"/rest/v1/contato?empresa_id=eq.{emp2}", "PATCH", {"nome": "invadido"}, token=t1)
s2, conf = chamar("/rest/v1/contato?select=nome", token=t2)
ok("A não altera contato de B", [c["nome"] for c in conf] == ["Cliente do B"], conf)

chamar(f"/rest/v1/contato?empresa_id=eq.{emp2}", "DELETE", token=t1)
s2, conf = chamar("/rest/v1/contato?select=nome", token=t2)
ok("A não apaga contato de B", len(conf) == 1, conf)

s, emps = chamar("/rest/v1/empresa?select=nome", token=t1)
ok("A vê só a própria empresa", len(emps) == 1 and "MP" in emps[0]["nome"], emps)

print("\n=== Convite ===")
s, codigo = chamar("/rest/v1/rpc/criar_convite", "POST", {"p_email": e3}, token=t1)
ok("administrador gera convite", s == 200 and isinstance(codigo, str) and len(codigo) >= 40,
   f"{len(codigo) if isinstance(codigo,str) else codigo} caracteres")

s, r = chamar("/rest/v1/rpc/aceitar_convite", "POST",
              {"p_codigo": codigo, "p_nome_usuario": "Caio Teste"}, token=t2)
ok("convite não serve para e-mail diferente", s != 200, r.get("message") if isinstance(r, dict) else r)

s, empC = chamar("/rest/v1/rpc/aceitar_convite", "POST",
                 {"p_codigo": codigo, "p_nome_usuario": "Caio Teste"}, token=t3)
ok("convidado entra no escritório de A", s == 200 and empC == emp1, empC)

s, vistosC = chamar("/rest/v1/contato?select=nome", token=t3)
ok("convidado já enxerga os dados de A", [c["nome"] for c in vistosC] == ["Cliente do A"], vistosC)

s, r = chamar("/rest/v1/rpc/criar_convite", "POST", {"p_email": "x@y.com"}, token=t3)
ok("convidado não é administrador e não convida", s != 200, r.get("message") if isinstance(r, dict) else r)

s, r = chamar("/rest/v1/rpc/aceitar_convite", "POST",
              {"p_codigo": codigo, "p_nome_usuario": "De novo"}, token=t3)
ok("convite não pode ser reusado", s != 200, r.get("message") if isinstance(r, dict) else r)

print("\n=== Login com senha errada ===")
s, r = chamar("/auth/v1/token?grant_type=password", "POST",
              {"email": e1, "password": "senha-errada"})
ok("senha errada é recusada", s != 200, r.get("error_description") if isinstance(r, dict) else s)

s, r = chamar("/auth/v1/token?grant_type=password", "POST", {"email": e1, "password": SENHA})
ok("senha certa entra e devolve token", s == 200 and "access_token" in r)

print()
print(">>> todos os casos passaram" if not falhas else f">>> {len(falhas)} FALHAS: {falhas}")
print(f"\ncontas de teste criadas: {e1}, {e2}, {e3}")
