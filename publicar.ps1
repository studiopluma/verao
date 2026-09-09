<#
    Gera o Verao.exe e, se quiser, cria o atalho na área de trabalho.

    Uso:
        .\publicar.ps1                 gera o executável
        .\publicar.ps1 -Atalho         gera e cria o atalho
        .\publicar.ps1 -Leve           gera uma versão pequena, que exige
                                       o .NET 10 instalado na máquina

    O resultado fica em  publicado\Verao.exe
#>

param(
    [switch]$Atalho,
    [switch]$Leve
)

$ErrorActionPreference = 'Stop'

$raiz    = $PSScriptRoot
$projeto = Join-Path $raiz 'src\Verao.App\Verao.App.csproj'
$destino = Join-Path $raiz 'publicado'

Write-Host ''
Write-Host '  Publicando o Verão...' -ForegroundColor DarkYellow
Write-Host ''

if (Test-Path $destino) {
    Remove-Item $destino -Recurse -Force
}

# Sem trimming de propósito: o Avalonia carrega telas por reflexão e o cortador
# de código removeria partes que só são usadas em tempo de execução.
$opcoes = @(
    '-c', 'Release',
    '-r', 'win-x64',
    '-o', $destino,
    '-p:PublishSingleFile=true',
    '-p:IncludeNativeLibrariesForSelfExtract=true',
    '-p:PublishTrimmed=false',
    '-p:DebugType=none'
)

if ($Leve) {
    # Depende do .NET 10 instalado, mas o arquivo fica em poucos megabytes.
    $opcoes += '--self-contained', 'false'
} else {
    # Roda em qualquer Windows, sem instalar nada antes.
    $opcoes += '--self-contained', 'true'
    $opcoes += '-p:PublishReadyToRun=true'
}

dotnet publish $projeto @opcoes

if ($LASTEXITCODE -ne 0) {
    Write-Host ''
    Write-Host '  A publicação falhou. O erro está acima.' -ForegroundColor Red
    exit 1
}

$exe = Join-Path $destino 'Verao.exe'
$tamanho = [math]::Round((Get-Item $exe).Length / 1MB, 1)

Write-Host ''
Write-Host "  Pronto: $exe  ($tamanho MB)" -ForegroundColor Green

if ($Atalho) {
    $area = [Environment]::GetFolderPath('Desktop')
    $link = Join-Path $area 'Verao.lnk'

    $shell = New-Object -ComObject WScript.Shell
    $atalhoObj = $shell.CreateShortcut($link)
    $atalhoObj.TargetPath = $exe
    $atalhoObj.WorkingDirectory = $destino
    $atalhoObj.IconLocation = $exe
    $atalhoObj.Description = 'Verão — o aplicativo do escritório'
    $atalhoObj.Save()

    Write-Host "  Atalho criado em: $link" -ForegroundColor Green
}

Write-Host ''
Write-Host '  Seus dados continuam em %APPDATA%\Verao — publicar não os toca.' -ForegroundColor DarkGray
Write-Host ''
