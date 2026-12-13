<#
    Gera o instalador do Verão e o pacote de atualização.

    Uso:
        .\empacotar.ps1                gera a versão do .csproj
        .\empacotar.ps1 -Versao 0.7.0  gera uma versão específica

    O empacotamento inteiro (todo histórico, usado para calcular os deltas)
    fica em  lancamentos\ . Quem vai para a web é só  publicar-site\ , gerada
    de novo a cada chamada com apenas o que a versão atual precisa — sem
    isso, cada lançamento jogaria mais um pacote de ~53 MB no site que
    ninguém mais baixa.

    Diferença para o publicar.ps1: aquele faz um .exe solto, que a pessoa
    precisa guardar em algum lugar e trocar na mão a cada versão. Este faz um
    instalador de dois cliques, e o aplicativo instalado passa a se atualizar
    sozinho — a partir da segunda versão, ninguém precisa fazer nada.
#>

param(
    [string]$Versao,

    # Arquivo .json do Azure Artifact Signing (antigo Trusted Signing). Sem ele
    # o pacote sai sem assinatura, como sempre saiu: serve para o site, mas a
    # Microsoft Store recusa instalador nao assinado por autoridade confiavel.
    [string]$Assinatura,

    # Frases curtas, em linguagem de quem usa, sobre o que mudou. Vao no
    # versao.json (que o site do Studio Pluma le).
    [string[]]$Novidades = @()
)

$ErrorActionPreference = 'Stop'

$raiz    = $PSScriptRoot
$projeto = Join-Path $raiz 'src\Verao.App\Verao.App.csproj'
$palco   = Join-Path $raiz 'obj\empacotar'
$destino = Join-Path $raiz 'lancamentos'

if (-not $Versao) {
    $xml = [xml](Get-Content $projeto)
    $Versao = $xml.Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1
}

Write-Host ''
Write-Host "  Empacotando o Verao $Versao..." -ForegroundColor DarkYellow
Write-Host ''

# A ferramenta de empacotar e uma so, global. Instalar de novo nao atrapalha.
if (-not (Get-Command vpk -ErrorAction SilentlyContinue)) {
    Write-Host '  Instalando a ferramenta vpk...' -ForegroundColor DarkGray
    dotnet tool install -g vpk
    $env:PATH += ";$env:USERPROFILE\.dotnet\tools"
}

if (Test-Path $palco) { Remove-Item $palco -Recurse -Force }

# Com --self-contained: o .NET viaja dentro do pacote. Fica maior, e vale a
# pena -- ninguem no escritorio vai instalar o .NET antes de abrir um app de
# gestao, e "nao abriu" e o pior que pode acontecer numa primeira impressao.
# O tamanho pesa so na primeira instalacao: as atualizacoes seguintes mandam
# apenas o que mudou.
dotnet publish $projeto -c Release -r win-x64 --self-contained -o $palco `
    -p:PublishSingleFile=false -p:DebugType=none

if ($LASTEXITCODE -ne 0) {
    Write-Host '  A compilacao falhou. O erro esta acima.' -ForegroundColor Red
    exit 1
}

$argsAssinatura = @()
if ($Assinatura) {
    if (-not (Test-Path $Assinatura)) {
        Write-Host "  Arquivo de assinatura nao encontrado: $Assinatura" -ForegroundColor Red
        exit 1
    }
    $argsAssinatura = @('--azureTrustedSignFile', $Assinatura)
}

vpk pack `
    --packId StudioPluma.Verao `
    --packTitle 'Verao' `
    --packAuthors 'Studio Pluma' `
    --packVersion $Versao `
    --packDir $palco `
    --mainExe Verao.exe `
    --icon (Join-Path $raiz 'src\Verao.App\Assets\verao.ico') `
    --outputDir $destino `
    @argsAssinatura

if ($LASTEXITCODE -ne 0) {
    Write-Host '  O empacotamento falhou. O erro esta acima.' -ForegroundColor Red
    exit 1
}

# A pagina de download mora junto do que ela oferece. Assim "subir a pasta"
# publica o site e o canal de atualizacao de uma vez so, e nunca ha uma
# pagina anunciando uma versao que nao esta la.
Copy-Item (Join-Path $raiz 'site\index.html') $destino -Force

# O numero da versao aparece na pagina; atualiza junto para nao mentir.
$pagina = Join-Path $destino 'index.html'
(Get-Content $pagina -Raw -Encoding UTF8) `
    -replace 'Vers&atilde;o [0-9]+\.[0-9]+\.[0-9]+', "Versão $Versao" `
    -replace 'Versão [0-9]+\.[0-9]+\.[0-9]+', "Versão $Versao" |
    Set-Content $pagina -Encoding UTF8 -NoNewline

# --------------------------------------------------------------------------
# "lancamentos" acumula toda versao ja gerada -- de proposito, e o vpk
# precisa disso: e contra o full.nupkg antigo que ele calcula o delta da
# versao nova. So que subir a pasta INTEIRA pro site jogaria, a cada
# lancamento, mais um pacote full de ~53 MB que ninguem mais baixa -- quem
# esta numa versao antiga qualquer sempre cai para o full da versao atual, e
# so ele (mais o delta da versao imediatamente anterior, para quem acabou de
# atualizar) precisa estar la. "publicar-site" e essa pasta enxuta: recriada
# do zero a cada empacotamento, nunca apaga nada de "lancamentos".
# --------------------------------------------------------------------------
$paraPublicar = Join-Path $raiz 'publicar-site'
if (Test-Path $paraPublicar) { Remove-Item $paraPublicar -Recurse -Force }
New-Item -ItemType Directory -Path $paraPublicar | Out-Null

Copy-Item $pagina $paraPublicar
Copy-Item (Join-Path $destino 'assets.win.json') $paraPublicar
Copy-Item (Join-Path $destino 'StudioPluma.Verao-win-Setup.exe') $paraPublicar
Copy-Item (Join-Path $destino 'StudioPluma.Verao-win-Portable.zip') $paraPublicar
Copy-Item (Join-Path $destino "StudioPluma.Verao-$Versao-full.nupkg") $paraPublicar

# So existe a partir da segunda versao (a primeira nao tem uma anterior para
# comparar).
$deltaOrigem = Join-Path $destino "StudioPluma.Verao-$Versao-delta.nupkg"
if (Test-Path $deltaOrigem) { Copy-Item $deltaOrigem $paraPublicar }

# RELEASES e releases.win.json saem do vpk com o historico inteiro -- aqui
# ficam so as linhas desta versao, que e o que de fato esta nesta pasta.
Get-Content (Join-Path $destino 'RELEASES') |
    Where-Object { $_ -match [regex]::Escape("-$Versao-") } |
    Set-Content (Join-Path $paraPublicar 'RELEASES') -Encoding UTF8

$releasesJson = Get-Content (Join-Path $destino 'releases.win.json') -Raw | ConvertFrom-Json
$releasesJson.Assets = @($releasesJson.Assets | Where-Object { $_.Version -eq $Versao })
$releasesJson | ConvertTo-Json -Depth 5 -Compress |
    Set-Content (Join-Path $paraPublicar 'releases.win.json') -Encoding UTF8 -NoNewline

# Copia do instalador para a Microsoft Store. A Store guarda o endereco e a
# impressao digital do arquivo: se o conteudo mudar sob o mesmo endereco, a
# instalacao passa a falhar para todo mundo. Por isso cada versao tem a sua
# pasta e esta copia NUNCA e sobrescrita -- o Setup.exe da raiz muda a cada
# lancamento, este nao.
if ($Assinatura) {
    $paraLoja = Join-Path $paraPublicar "loja\$Versao"
    New-Item -ItemType Directory -Path $paraLoja -Force | Out-Null
    Copy-Item (Join-Path $destino 'StudioPluma.Verao-win-Setup.exe') `
              (Join-Path $paraLoja "StudioPluma.Verao-Setup-$Versao.exe")
    Write-Host "  Copia para a Store: loja\$Versao\StudioPluma.Verao-Setup-$Versao.exe" -ForegroundColor Gray
}
else {
    Write-Host '  Sem -Assinatura: pacote nao assinado, nao serve para a Store.' -ForegroundColor DarkYellow
}

& (Join-Path $raiz 'publicar-extras.ps1') -Versao $Versao -Novidades $Novidades -Pasta $paraPublicar

Write-Host ''
Write-Host "  Pronto: $paraPublicar" -ForegroundColor Green
Write-Host ''
Write-Host '  Suba a pasta INTEIRA para https://verao.studiopluma.org' -ForegroundColor Gray
Write-Host '  Nela vao a pagina de download, o Setup.exe e so os arquivos que a' -ForegroundColor Gray
Write-Host "  versao $Versao precisa para instalar ou atualizar." -ForegroundColor Gray
Write-Host '  Subir so o Setup.exe faz a pagina funcionar e ninguem atualizar.' -ForegroundColor Gray
Write-Host ''
Write-Host "  (O historico completo continua em $destino -- nao suba essa" -ForegroundColor DarkGray
Write-Host '  pasta, ela e so a area de trabalho do empacotamento.)' -ForegroundColor DarkGray
Write-Host ''
