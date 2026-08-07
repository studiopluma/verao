-- Imita o mínimo do Supabase para conseguir testar as políticas localmente.
create extension if not exists pgcrypto;

do $$ begin
    if not exists (select 1 from pg_roles where rolname = 'anon') then
        create role anon nologin;
    end if;
    if not exists (select 1 from pg_roles where rolname = 'authenticated') then
        create role authenticated nologin;
    end if;
end $$;

drop schema if exists auth cascade;
create schema auth;

create table auth.users (
    id    uuid primary key default gen_random_uuid(),
    email text not null
);

-- No Supabase isto sai do token; aqui sai de uma variável de sessão.
create or replace function auth.uid()
returns uuid
language sql
stable
as $$
    select nullif(current_setting('gea.usuario', true), '')::uuid
$$;

grant usage on schema auth to authenticated, anon;
grant select on auth.users to authenticated;
