<#
    Completa a pasta publicar-site com o que o site e o agente do pacote pedem
    (ver "INSTRUCOES-PARA-O-AGENTE-DO-PACOTE.md", na pasta do Drive):

      * versao.json  -- versao, data, tamanho e sha256 do instalador, novidades.
                        E o que o botao "Baixar para Windows" do site do Studio
                        Pluma le para saber qual e a versao mais nova.
      * _headers     -- deixa o site do Studio Pluma ler o versao.json (CORS) e
                        impede que um navegador guarde uma versao velha dele.
      * index.html   -- a pagina de download, com a versao e o tamanho certos.

    O empacotar.ps1 chama este arquivo no fim. Pode ser chamado sozinho sobre
    uma publicar-site ja pronta (foi como saiu a 1.0.2, que ja estava empacotada).

    Uso:
        .\publicar-extras.ps1 -Versao 1.0.2 -Novidades 'Frase 1','Frase 2'
#>

param(
    [Parameter(Mandatory)][string]$Versao,
    [string[]]$Novidades = @(),
    # Data da versao (AAAA-MM-DD). Sem ela vale hoje.
    [string]$Data = (Get-Date -Format 'yyyy-MM-dd'),
    [string]$Pasta
)

$ErrorActionPreference = 'Stop'
$raiz = if ($PSScriptRoot) { $PSScriptRoot } else { Split-Path -Parent $MyInvocation.MyCommand.Path }
if (-not $Pasta) { $Pasta = Join-Path $raiz 'publicar-site' }
$utf8 = New-Object System.Text.UTF8Encoding($false)

$instalador = Join-Path $Pasta 'StudioPluma.Verao-win-Setup.exe'
if (-not (Test-Path $instalador)) { throw "Nao achei o instalador em $instalador" }

$tamanho = (Get-Item $instalador).Length
$sha256  = (Get-FileHash $instalador -Algorithm SHA256).Hash.ToLowerInvariant()
$mb      = [int][math]::Round($tamanho / 1e6)

# --- a pagina de download: versao e tamanho verdadeiros -------------------
$pagina = Get-Content (Join-Path $raiz 'site\index.html') -Raw -Encoding UTF8
$pagina = $pagina `
    -replace 'Vers&atilde;o [0-9]+\.[0-9]+\.[0-9]+', "Versão $Versao" `
    -replace 'Versão [0-9]+\.[0-9]+\.[0-9]+', "Versão $Versao" `
    -replace '(&middot; )[0-9]+( MB &middot;)', "`${1}$mb`${2}"
[IO.File]::WriteAllText((Join-Path $Pasta 'index.html'), $pagina, $utf8)

# --- _headers -------------------------------------------------------------
$cabecalhos = @'
/versao.json
  Access-Control-Allow-Origin: *
  Cache-Control: public, max-age=0, must-revalidate
'@
[IO.File]::WriteAllText((Join-Path $Pasta '_headers'), $cabecalhos.Replace("`r`n", "`n") + "`n", $utf8)

# --- versao.json ----------------------------------------------------------
$json = [ordered]@{
    versao         = $Versao
    data           = $Data
    instalador     = 'https://verao.studiopluma.org/StudioPluma.Verao-win-Setup.exe'
    tamanho_bytes  = $tamanho
    sha256         = $sha256
    windows_minimo = '10'
    novidades      = @($Novidades)
}
[IO.File]::WriteAllText((Join-Path $Pasta 'versao.json'), ($json | ConvertTo-Json -Depth 4), $utf8)

Write-Host "  versao.json, _headers e index.html prontos em $Pasta" -ForegroundColor Green
Write-Host "  Instalador: $mb MB, sha256 $sha256" -ForegroundColor Gray
