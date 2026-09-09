using Microsoft.Data.Sqlite;

namespace Verao.Data.Servidor;

/// <summary>
/// Estrutura do banco local que espelha o servidor.
///
/// Duas diferenças em relação ao banco antigo, e as duas importam:
///
/// Os identificadores são texto, no mesmo formato do servidor, e são gerados
/// pelo aplicativo. Assim a mesma linha tem a mesma chave nos dois lados, e
/// enviar uma alteração é só repetir a linha lá — sem tabela de correspondência
/// entre número local e identificador remoto.
///
/// Cada tabela tem gatilhos que anotam toda inserção, alteração e remoção numa
/// fila de pendências. É isso que dispensa lembrar de avisar o servidor em cada
/// um dos métodos de gravação: esquecer deixa de ser possível.
/// </summary>
public static class EsquemaEspelho
{
    /// <summary>Tabelas que existem dos dois lados e são sincronizadas.</summary>
    public static readonly string[] Tabelas =
    [
        "membro", "contato", "projeto", "coluna", "tarefa",
        "checklist_item", "registro_tempo", "dia_sem_trabalho", "config",
        "modelo", "modelo_tarefa", "modelo_item"
    ];

    public static void Criar(SqliteConnection con)
    {
        using var cmd = con.CreateCommand();
        cmd.CommandText = """
            create table if not exists membro (
                id text collate nocase primary key, nome text not null default '', cargo text not null default '',
                iniciais text not null default '', email text not null default '',
                telefone text not null default '', documento text not null default '',
                cep text not null default '', logradouro text not null default '',
                numero text not null default '', complemento text not null default '',
                bairro text not null default '', cidade text not null default '',
                uf text not null default '', observacoes text not null default '',
                ativo integer not null default 1, criado_em text not null default '',
                usuario_id text collate nocase
            );

            create table if not exists contato (
                id text collate nocase primary key, nome text not null default '', tipo integer not null default 0,
                papel integer not null default 0, documento text not null default '',
                email text not null default '', telefone text not null default '',
                cep text not null default '', logradouro text not null default '',
                numero text not null default '', complemento text not null default '',
                bairro text not null default '', cidade text not null default '',
                uf text not null default '', observacoes text not null default '',
                criado_em text not null default ''
            );

            create table if not exists projeto (
                id text collate nocase primary key, nome text not null default '', codigo text not null default '',
                cliente text not null default '', contato_id text collate nocase,
                situacao integer not null default 0, inicio text, entrega text,
                criado_em text not null default ''
            );

            create table if not exists coluna (
                id text collate nocase primary key, nome text not null default '',
                ordem integer not null default 0, conclui integer not null default 0
            );

            create table if not exists tarefa (
                id text collate nocase primary key, titulo text not null default '',
                descricao text not null default '', projeto_id text collate nocase, membro_id text collate nocase,
                coluna_id text collate nocase not null default '', prioridade integer not null default 1,
                etapa text not null default '',
                prazo text, inicio text, duracao_dias integer not null default 1,
                depende_de text, folga_dias integer not null default 0,
                ordem integer not null default 0, criada_em text not null default '',
                concluida_em text
            );

            create table if not exists checklist_item (
                id text collate nocase primary key, tarefa_id text collate nocase not null default '',
                texto text not null default '', feito integer not null default 0,
                ordem integer not null default 0
            );

            -- Horas trabalhadas. "fim" nulo é o cronômetro ainda correndo, e
            -- sobrevive ao fechamento do aplicativo de propósito.
            create table if not exists registro_tempo (
                id text collate nocase primary key,
                tarefa_id text collate nocase not null default '',
                usuario_id text collate nocase not null default '',
                inicio text not null default '', fim text,
                descricao text not null default '', criado_em text not null default ''
            );

            create table if not exists dia_sem_trabalho (
                id text collate nocase primary key, data text not null unique,
                motivo text not null default ''
            );

            create table if not exists config (
                id text collate nocase primary key, chave text not null unique, valor text not null default ''
            );

            create table if not exists modelo (
                id text collate nocase primary key, nome text not null default '',
                descricao text not null default '', criado_em text not null default ''
            );

            create table if not exists modelo_tarefa (
                id text collate nocase primary key,
                modelo_id text collate nocase not null default '',
                etapa text not null default '', titulo text not null default '',
                descricao text not null default '', prioridade integer not null default 1,
                duracao_dias integer not null default 1, folga_dias integer not null default 0,
                depende_de text collate nocase, ordem integer not null default 0
            );

            create table if not exists modelo_item (
                id text collate nocase primary key,
                modelo_tarefa_id text collate nocase not null default '',
                texto text not null default '', ordem integer not null default 0
            );

            create index if not exists ix_modelo_tarefa on modelo_tarefa(modelo_id, ordem);
            create index if not exists ix_modelo_item on modelo_item(modelo_tarefa_id, ordem);
            create index if not exists ix_tarefa_coluna on tarefa(coluna_id, ordem);
            create index if not exists ix_checklist_tarefa on checklist_item(tarefa_id, ordem);
            create index if not exists ix_dia_data on dia_sem_trabalho(data);
            create index if not exists ix_tempo_tarefa on registro_tempo(tarefa_id, inicio);
            create index if not exists ix_tempo_usuario on registro_tempo(usuario_id, inicio);

            -- O servidor tem um índice único de "um cronômetro aberto por
            -- pessoa" e aqui, de propósito, não existe o equivalente. Três
            -- razões, para ninguém acrescentá-lo achando que corrige algo:
            --
            -- Ele não pegaria o caso que preocupa — duas máquinas na mesma
            -- conta —, porque a segunda só erra enquanto ainda não recebeu a
            -- linha da primeira, e o que não chegou não colide com nada.
            --
            -- Ele seria mais rígido que o servidor. Lá, quem perde a conta
            -- fica com "usuario_id" nulo, e nulos não se comparam entre si:
            -- vários abertos convivem. Aqui a coluna é texto e o nulo vira
            -- vazio, que é igual a vazio — linhas legítimas seriam recusadas
            -- na descida e o sincronismo pararia.
            --
            -- E ele roda na abertura, sem proteção: um espelho que já tivesse
            -- duas linhas abertas impediria o aplicativo de abrir.

            -- Fila do que ainda não subiu. "operacao" é 'gravar' ou 'apagar'.
            create table if not exists pendente (
                tabela    text not null,
                linha_id  text not null,
                operacao  text not null,
                marcado_em text not null default (datetime('now')),
                primary key (tabela, linha_id)
            );

            -- Quando o próprio download está escrevendo, os gatilhos ficam
            -- calados: o que veio do servidor não precisa voltar para ele.
            create table if not exists sinalizador (
                chave text primary key,
                valor integer not null
            );

            insert or ignore into sinalizador (chave, valor) values ('baixando', 0);

            -- Até onde este espelho já leu o servidor. Fica fora de "config"
            -- de propósito: config sobe para o servidor, e este marco é de
            -- cada máquina.
            create table if not exists marca (
                chave text primary key,
                valor text not null
            );
            """;
        cmd.ExecuteNonQuery();

        // Quando cada linha mudou, segundo o relógio do servidor. Guardar isto
        // do lado de cá permite saber se a linha que desceu é de fato diferente
        // da que já estava aqui — sem isso, a sobreposição de segurança entre
        // duas leituras faria a tela se refazer a cada ciclo, à toa.
        foreach (var t in Tabelas)
        {
            using var alterar = con.CreateCommand();
            alterar.CommandText =
                $"alter table {t} add column atualizado_em text not null default '';";
            try { alterar.ExecuteNonQuery(); }
            catch (SqliteException) { /* já existe: é o caso comum */ }
        }

        // Espelho criado antes de a etapa existir.
        using (var etapa = con.CreateCommand())
        {
            etapa.CommandText = "alter table tarefa add column etapa text not null default '';";
            try { etapa.ExecuteNonQuery(); }
            catch (SqliteException) { /* já existe */ }
        }

        CriarGatilhos(con);
    }

    private static void CriarGatilhos(SqliteConnection con)
    {
        foreach (var t in Tabelas)
        {
            using var cmd = con.CreateCommand();
            cmd.CommandText = $"""
                drop trigger if exists {t}_inserido;
                drop trigger if exists {t}_alterado;
                drop trigger if exists {t}_removido;

                create trigger {t}_inserido after insert on {t}
                when (select valor from sinalizador where chave = 'baixando') = 0
                begin
                    insert into pendente (tabela, linha_id, operacao)
                    values ('{t}', new.id, 'gravar')
                    on conflict(tabela, linha_id) do update set operacao = 'gravar';
                end;

                create trigger {t}_alterado after update on {t}
                when (select valor from sinalizador where chave = 'baixando') = 0
                begin
                    insert into pendente (tabela, linha_id, operacao)
                    values ('{t}', new.id, 'gravar')
                    on conflict(tabela, linha_id) do update set operacao = 'gravar';
                end;

                create trigger {t}_removido after delete on {t}
                when (select valor from sinalizador where chave = 'baixando') = 0
                begin
                    insert into pendente (tabela, linha_id, operacao)
                    values ('{t}', old.id, 'apagar')
                    on conflict(tabela, linha_id) do update set operacao = 'apagar';
                end;
                """;
            cmd.ExecuteNonQuery();
        }
    }

    /// <summary>Silencia os gatilhos enquanto o download escreve.</summary>
    public static void Baixando(SqliteConnection con, bool ligado)
    {
        using var cmd = con.CreateCommand();
        cmd.CommandText = "update sinalizador set valor = $v where chave = 'baixando';";
        cmd.Parameters.AddWithValue("$v", ligado ? 1 : 0);
        cmd.ExecuteNonQuery();
    }
}
