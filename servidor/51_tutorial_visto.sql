-- ============================================================================
--  51 — Tutoriais: qual tela cada pessoa já viu (1.0)
--
--  O aplicativo mostra um cartão de ajuda na primeira vez que a pessoa abre cada tela.
--  "Já vi / não mostrar de novo" fica AQUI, no servidor, e não num arquivo do computador:
--  quem trocar de computador, ou reinstalar, não vê tudo de novo.
--
--  tutorial_visto
--      usuario_id   quem viu (sempre a conta logada)
--      tela         o nome estável da tela (ex.: 'projetos'), escolhido pelo aplicativo
--      versao       a versão do tutorial que a pessoa viu. Quando o conteúdo de uma tela
--                   muda a ponto de valer rever, o aplicativo sobe a versão e o cartão
--                   volta a aparecer para quem viu uma versão menor.
--      visto_em     quando
--
--  Cada pessoa lê e grava SÓ as próprias linhas; ninguém, nem administrador, vê o que os
--  colegas já viram. Sem DELETE para o aplicativo. Não entra no espelho local nem no
--  sincronismo: é uma tabela pequena, por pessoa, lida uma vez ao entrar.
--
--  O aplicativo grava com INSERT ... ON CONFLICT (usuario_id, tela) DO UPDATE. Por isso a
--  política de INSERT confere o mesmo que a de UPDATE (ver o 49: o Postgres confere o
--  INSERT antes de perceber que a linha já existe).
--
--  Rodar ANTES de instalar a 1.0. Sem esta tabela o aplicativo só não mostra os tutoriais
--  (trata o erro como "não sei o que já foi visto" e fica quieto). Pode rodar mais de uma vez.
--
--  Para desfazer:  drop table if exists tutorial_visto;
-- ============================================================================

create table if not exists tutorial_visto (
    usuario_id  uuid not null references perfil(id) on delete cascade,
    tela        text not null,
    versao      integer not null default 1,
    visto_em    timestamptz not null default now(),
    primary key (usuario_id, tela),
    constraint tutorial_visto_tela check (length(tela) between 1 and 60),
    constraint tutorial_visto_versao check (versao >= 1)
);

alter table tutorial_visto enable row level security;

drop policy if exists tutorial_visto_ler on tutorial_visto;
create policy tutorial_visto_ler on tutorial_visto
    for select to authenticated
    using (usuario_id = auth.uid());

drop policy if exists tutorial_visto_gravar on tutorial_visto;
create policy tutorial_visto_gravar on tutorial_visto
    for insert to authenticated
    with check (usuario_id = auth.uid());

drop policy if exists tutorial_visto_atualizar on tutorial_visto;
create policy tutorial_visto_atualizar on tutorial_visto
    for update to authenticated
    using (usuario_id = auth.uid())
    with check (usuario_id = auth.uid());

grant select, insert, update on tutorial_visto to authenticated;
revoke delete on tutorial_visto from authenticated;
revoke all on tutorial_visto from anon;
