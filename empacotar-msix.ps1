<#
    Gera o pacote .msix do Verão para enviar à Microsoft Store.

    Uso (depois de reservar o nome no Partner Center, em
    "Gerenciamento do produto > Identidade do produto"):

        .\empacotar-msix.ps1 `
            -Nome            '12345StudioPluma.Verao' `
            -Publicador      'CN=00000000-0000-0000-0000-000000000000' `
            -NomePublicador  'Studio Pluma'

    A versão vem do .csproj (0.9.4 vira 0.9.4.0). Sem os três parametros de
    identidade o script ainda monta um pacote de RASCUNHO, para conferir que o
    empacotamento funciona -- mas a Store recusa um pacote assim.

    Nao ha assinatura aqui, de proposito: a Microsoft assina o pacote ao
    aprovar. Por isso este caminho nao precisa de certificado.

    O que a Store exige da versao: o quarto numero tem de ser 0, e cada envio
    tem de ter numero maior que o anterior.

    Diferenca para o empacotar.ps1: aquele gera o instalador do site (Velopack),
    que se atualiza sozinho. Este gera o pacote da Loja, que e atualizado pela
    propria Store. Os dois podem existir ao mesmo tempo.
#>

param(
    [string]$Versao,
    [string]$Nome           = 'SUBSTITUIR.Verao',
    [string]$Publicador     = 'CN=SUBSTITUIR',
    [string]$NomePublicador = 'Studio Pluma'
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

$raiz    = $PSScriptRoot
$projeto = Join-Path $raiz 'src\Verao.App\Verao.App.csproj'
$modelo  = Join-Path $raiz 'loja\msix\AppxManifest.xml.modelo'
$icone   = Join-Path $raiz 'src\Verao.App\Assets\verao.ico'
$palco   = Join-Path $raiz 'obj\msix'
$saida   = Join-Path $raiz 'lancamentos-loja'

if (-not $Versao) {
    $xml = [xml](Get-Content $projeto)
    $Versao = $xml.Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1
}

$partes = $Versao.Split('.')
if ($partes.Count -ne 3) {
    Write-Host "  Versao '$Versao' invalida: use tres numeros, como 0.9.4." -ForegroundColor Red
    exit 1
}
$versaoLoja = "$Versao.0"

$rascunho = ($Nome -like 'SUBSTITUIR*') -or ($Publicador -like '*SUBSTITUIR*')

# O makeappx vem com o Windows SDK. Pega o mais novo instalado.
$makeappx = Get-ChildItem 'C:\Program Files (x86)\Windows Kits\10\bin\*\x64\makeappx.exe' -ErrorAction SilentlyContinue |
    Sort-Object FullName -Descending | Select-Object -First 1 -ExpandProperty FullName
if (-not $makeappx) {
    Write-Host '  makeappx nao encontrado. Instale o Windows SDK:' -ForegroundColor Red
    Write-Host '    winget install Microsoft.WindowsSDK.10.0.26100' -ForegroundColor Gray
    exit 1
}

Write-Host ''
Write-Host "  Empacotando o Verao $versaoLoja para a Store..." -ForegroundColor DarkYellow
if ($rascunho) {
    Write-Host '  RASCUNHO: sem a identidade do Partner Center. A Store vai recusar este pacote.' -ForegroundColor DarkYellow
}
Write-Host ''

# Nada aqui apaga o que ja existe: cada empacotamento usa uma pasta de trabalho
# com a hora no nome, e as anteriores ficam onde estao.
$agora    = Get-Date -Format 'yyyyMMdd-HHmmss'
$conteudo = Join-Path $palco "$versaoLoja-$agora"

# Mesmo caso do empacotar.ps1: o .NET viaja junto, porque ninguem vai instala-lo
# antes de abrir um aplicativo de gestao.
dotnet publish $projeto -c Release -r win-x64 --self-contained -o $conteudo `
    -p:PublishSingleFile=false -p:DebugType=none
if ($LASTEXITCODE -ne 0) {
    Write-Host '  A compilacao falhou. O erro esta acima.' -ForegroundColor Red
    exit 1
}

# ------------------------------------------------------------------ imagens
# Gerados do proprio .ico para o pacote nao depender de arquivos soltos. O .ico
# tem no maximo 128 px de resolucao util: serve para os icones pequenos da
# Loja; a arte grande da listagem (300 px e as capturas) e enviada a parte no
# Partner Center, nao vai dentro do pacote.
$assets = Join-Path $conteudo 'Assets'
New-Item -ItemType Directory -Path $assets -Force | Out-Null

# O Icon do .NET falha com quadros comprimidos em PNG, que e o caso do
# verao.ico. Entao le-se o maior quadro direto da estrutura do arquivo.
function Ler-MaiorQuadroDoIco([string]$caminho) {
    $b = [System.IO.File]::ReadAllBytes($caminho)
    $n = [BitConverter]::ToUInt16($b, 4)
    $melhor = $null
    for ($i = 0; $i -lt $n; $i++) {
        $o = 6 + 16 * $i
        $lado = if ($b[$o] -eq 0) { 256 } else { [int]$b[$o] }
        $tam  = [BitConverter]::ToUInt32($b, $o + 8)
        $pos  = [BitConverter]::ToUInt32($b, $o + 12)
        if ($null -eq $melhor -or $lado -gt $melhor.Lado) {
            $melhor = @{ Lado = $lado; Tam = $tam; Pos = $pos }
        }
    }
    $png = $b[$melhor.Pos] -eq 0x89 -and $b[$melhor.Pos + 1] -eq 0x50
    if (-not $png) {
        throw 'O quadro maior do .ico nao e PNG; o script precisa ser ajustado.'
    }
    $ms = [System.IO.MemoryStream]::new($b, [int]$melhor.Pos, [int]$melhor.Tam)
    return [System.Drawing.Bitmap]::new($ms)
}

$fonte = Ler-MaiorQuadroDoIco $icone

function Salvar-Logo([int]$lado, [string]$arquivo) {
    $bmp = [System.Drawing.Bitmap]::new($lado, $lado)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
    $g.SmoothingMode     = [System.Drawing.Drawing2D.SmoothingMode]::HighQuality
    $g.PixelOffsetMode   = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $g.Clear([System.Drawing.Color]::Transparent)
    $g.DrawImage($fonte, 0, 0, $lado, $lado)
    $g.Dispose()
    $bmp.Save((Join-Path $assets $arquivo), [System.Drawing.Imaging.ImageFormat]::Png)
    $bmp.Dispose()
}

Salvar-Logo 50  'StoreLogo.png'
Salvar-Logo 44  'Square44x44Logo.png'
Salvar-Logo 150 'Square150x150Logo.png'
$fonte.Dispose()

# --------------------------------------------------------------- manifesto
$manifesto = Get-Content $modelo -Raw -Encoding UTF8
$manifesto = $manifesto.Replace('{{NOME}}', $Nome).
                        Replace('{{PUBLICADOR}}', $Publicador).
                        Replace('{{NOME_PUBLICADOR}}', $NomePublicador).
                        Replace('{{VERSAO}}', $versaoLoja)
[System.IO.File]::WriteAllText((Join-Path $conteudo 'AppxManifest.xml'), $manifesto,
                               [System.Text.UTF8Encoding]::new($false))

# ------------------------------------------------------------------ pacote
New-Item -ItemType Directory -Path $saida -Force | Out-Null
$sufixo  = if ($rascunho) { '-rascunho' } else { '' }
$arquivo = Join-Path $saida "StudioPluma.Verao-$versaoLoja$sufixo.msix"

# Se ja existe um pacote desta versao, o novo ganha a hora no nome em vez de
# sobrescrever o antigo.
if (Test-Path $arquivo) {
    $arquivo = Join-Path $saida "StudioPluma.Verao-$versaoLoja$sufixo-$agora.msix"
}

& $makeappx pack /d $conteudo /p $arquivo /nv
if ($LASTEXITCODE -ne 0) {
    Write-Host '  O makeappx falhou. O erro esta acima.' -ForegroundColor Red
    exit 1
}

$tamanho = [math]::Round((Get-Item $arquivo).Length / 1MB, 1)
Write-Host ''
Write-Host "  Pronto: $arquivo ($tamanho MB)" -ForegroundColor Green
Write-Host ''
if ($rascunho) {
    Write-Host '  Rascunho: so serve para conferir o empacotamento.' -ForegroundColor DarkYellow
}
else {
    Write-Host '  Envie este arquivo no Partner Center, em Pacotes.' -ForegroundColor Gray
}
Write-Host ''
