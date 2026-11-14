-- Verão — Financeiro: catálogo de tipos de projeto ganha o que o gerador de
-- formulário público de precificação precisa. Mesma tabela de sempre
-- (tipo_projeto) — é o catálogo único mencionado em TipoProjeto.cs, para não
-- existir duas listas de tipos de projeto dizendo coisas diferentes.
--
-- Três estratégias de cálculo de área ('area' | 'rooms' | 'slider'), um
-- preço por m² próprio do formulário público (diferente do fator m²/hora
-- interno, que continua alimentando o Custo Fixo), e o catálogo de
-- ambientes usado pelas estratégias "composição de ambientes" e "slider".
-- Ambientes viajam como JSON por serem uma lista pequena, editada inteira de
-- uma vez — não há motivo para uma tabela à parte só para isso.

alter table tipo_projeto
    add column if not exists estrategia_precificacao text not null default 'area';

alter table tipo_projeto
    add column if not exists preco_por_m2 numeric not null default 0;

alter table tipo_projeto
    add column if not exists area_direta numeric not null default 0;

alter table tipo_projeto
    add column if not exists area_slider numeric not null default 0;

alter table tipo_projeto
    add column if not exists multiplas_tipologias boolean not null default false;

alter table tipo_projeto
    add column if not exists quantidade_tipologias integer not null default 1;

alter table tipo_projeto
    add column if not exists ambientes_json text not null default '[]';

-- O restante do formulário público — título, descrição, campos do cliente,
-- perguntas/blocos e tema visual — não precisa de tabela nova: mora como um
-- JSON só, na tabela "config" que já existe e já sincroniza (chave
-- "precificacao.formulario"), o mesmo mecanismo genérico usado para as
-- outras preferências do escritório.
