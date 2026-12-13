# Política de privacidade

**Controlador:** Studio Pluma (MEI) — CNPJ 63.367.697/0001-53 — contato@studiopluma.org.
**Encarregado de proteção de dados (DPO):** Mayckon Vares — contato@studiopluma.org.

Esta política descreve o que o aplicativo **Verão** faz com os dados e vale para o serviço oficial do Studio Pluma
(`verao.studiopluma.org`). Se você compilar e hospedar o seu próprio servidor, os dados ficam com você.

## O que o aplicativo guarda e para onde vai

O Verão é um aplicativo de gestão de escritório. Os dados que você cadastra (projetos, tarefas, horas, contatos,
lançamentos financeiros, documentos, briefings e conversas) são **do seu escritório**.

- **No seu computador:** uma cópia cifrada do escritório (SQLCipher; a chave fica protegida pelo Windows em
  `%APPDATA%\Verao`) e o registro de funcionamento do aplicativo, sem o conteúdo do seu trabalho.
- **No servidor:** os mesmos dados ficam num banco hospedado no Supabase (região São Paulo, Brasil), isolado por
  escritório: um escritório nunca lê dados de outro.
- **Dados de conta:** e-mail, nome e a senha (guardada só em forma de resumo, nunca em texto aberto).

O aplicativo **não usa cookies, rastreadores nem publicidade** e não vende nem compartilha seus dados.

## Com quem os dados passam

| Quem | Para quê |
|---|---|
| Supabase (banco de dados e autenticação) | Guardar e sincronizar os dados do escritório e fazer o login |
| Netlify (hospedagem) | Servir o site e os arquivos de instalação e de atualização do aplicativo |

O aplicativo se conecta à internet para sincronizar com o servidor do escritório e para procurar atualizações em
`verao.studiopluma.org`. Fora isso, não envia informação a outros sistemas, a menos que você peça (por exemplo, ao
abrir um link).

## Quanto tempo guardamos

- Enquanto a conta do escritório estiver ativa, os dados ficam guardados.
- Depois de encerrada a conta, você tem **30 dias** para exportar ou reativar. Passado esse prazo, **apagamos** os
  dados do escritório do servidor.
- As cópias de segurança do provedor são mantidas por **30 dias**.

## Seus direitos (LGPD)

Você pode pedir acesso, correção, exportação e eliminação dos seus dados escrevendo para contato@studiopluma.org.
Respondemos em até 15 dias.

## Site

O site `verao.studiopluma.org` não usa rastreadores nem cookies de análise. A página de briefing carrega uma
biblioteca de um servidor externo (jsDelivr), que pode registrar o endereço IP de quem visita, como qualquer
servidor.

## Mudanças

Mudanças relevantes nesta política serão avisadas no aplicativo ou por e-mail, com 30 dias de antecedência.
