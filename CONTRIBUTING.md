# Como contribuir

Obrigado pelo interesse. Antes de abrir um pedido de mudança, leia o [CLAUDE.md](CLAUDE.md): ele explica as decisões
que não se enxergam lendo um arquivo por vez (por que o prazo é calculado e não guardado, por que a tela nunca grava
ao abrir, por que nunca se reescreve um SQL de `servidor/` já aplicado).

## Regras do projeto

- **Tudo em português**: classes, métodos, tabelas, colunas, commits e comentários.
- **Zero avisos** na compilação: `dotnet build Verao.slnx` deve terminar com `0 Warning(s)`.
- **SQL visível, sem ORM.**
- **Comentário explica o porquê**, não o quê.
- Mudança de servidor entra como um **arquivo novo** `servidor/NN_*.sql`; nunca edite um já aplicado.
- **Nenhum segredo** no repositório. A chave `service_role` do Supabase não entra aqui, em nenhuma circunstância.
- Mudança visível: renderize e olhe (veja a pasta `.previa`).

## Licença das contribuições

Ao enviar uma contribuição, você concorda que ela é distribuída sob a **GPL-3.0-or-later**, como o resto do projeto.

## Falhas de segurança

Não abra uma issue pública. Escreva para contato@studiopluma.org.
