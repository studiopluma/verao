<#
    Gera o instalador do Verão e o pacote de atualização.

    Uso:
        .\empacotar.ps1                gera a versão do .csproj
        .\empacotar.ps1 -Versao 0.7.0  gera uma versão específica

    O resultado fica em  lancamentos\  e é ELE que vai para a web.

    Diferença para o publicar.ps1: aquele faz um .exe solto, que a pessoa
    precisa guardar em algum lugar e trocar na mão a cada versão. Este faz um
    instalador de dois cliques, e o aplicativo instalado passa a se atualizar
    sozinho — a partir da segunda versão, ninguém precisa fazer nada.
#>

param(
    [string]$Versao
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

vpk pack `
    --packId StudioPluma.Verao `
    --packTitle 'Verao' `
    --packAuthors 'Studio Pluma' `
    --packVersion $Versao `
    --packDir $palco `
    --mainExe Verao.exe `
    --icon (Join-Path $raiz 'src\Verao.App\Assets\verao.ico') `
    --outputDir $destino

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

Write-Host ''
Write-Host "  Pronto: $destino" -ForegroundColor Green
Write-Host ''
Write-Host '  Suba a pasta INTEIRA para https://studiopluma.org/verao/' -ForegroundColor Gray
Write-Host '  Nela vao a pagina de download, o Setup.exe e os arquivos que o' -ForegroundColor Gray
Write-Host '  aplicativo instalado procura sozinho para se atualizar.' -ForegroundColor Gray
Write-Host '  Subir so o Setup.exe faz a pagina funcionar e ninguem atualizar.' -ForegroundColor Gray
Write-Host ''
